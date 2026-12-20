using System.Security.Claims;
using AccountWeb.Providers;
using Microsoft.AspNetCore.Authorization;

namespace AccountWeb.Tests;

public class AdminAccessTests
{
    [Fact]
    public void AdminUsers_FiltersBlankAndTrims()
    {
        var helper = TestSettings.Helper(new AccountWebSettings { AdminUsers = [" alice ", "", "  ", null!, "bob"] });
        Assert.Equal(["alice", "bob"], AdminAccess.AdminUsers(helper));
    }

    [Fact]
    public void AdminUsers_NullList_IsEmpty()
    {
        var helper = TestSettings.Helper(new AccountWebSettings { AdminUsers = null! });
        Assert.Empty(AdminAccess.AdminUsers(helper));
    }

    [Fact]
    public void AdminUsers_OtherSettings_IsEmpty()
    {
        Assert.Empty(AdminAccess.AdminUsers(TestSettings.Helper(new DFCommonLib.Config.AppSettings())));
        Assert.Empty(AdminAccess.AdminUsers(TestSettings.Helper(null)));
    }

    [Theory]
    [InlineData("alice", true)]
    [InlineData("ALICE", true)]
    [InlineData("  Alice ", true)]
    [InlineData("mallory", false)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    public void IsAdmin(string? username, bool expected)
    {
        var helper = TestSettings.Helper(new AccountWebSettings { AdminUsers = [" alice "] });
        Assert.Equal(expected, AdminAccess.IsAdmin(helper, username));
    }

    [Fact]
    public void IsAdmin_NonWebSettings_False()
    {
        Assert.False(AdminAccess.IsAdmin(TestSettings.Helper(new DFCommonLib.Config.AppSettings()), "alice"));
    }

    private static async Task<bool> Handle(AdminAuthorizationHandler handler, ClaimsPrincipal user)
    {
        var requirement = new AdminRequirement();
        var ctx = new AuthorizationHandlerContext([requirement], user, null);
        await handler.HandleAsync(ctx);
        return ctx.HasSucceeded;
    }

    [Fact]
    public async Task Handler_SucceedsOnlyForAdminClaim()
    {
        var handler = new AdminAuthorizationHandler(TestSettings.Helper(TestSettings.Configured("alice")));
        ClaimsPrincipal With(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

        Assert.True(await Handle(handler, With(new Claim(AdminAccess.UsernameClaim, "Alice"))));
        Assert.False(await Handle(handler, With(new Claim(AdminAccess.UsernameClaim, "bob"))));
        Assert.False(await Handle(handler, With(new Claim(ClaimTypes.Name, "alice"))));
        Assert.False(await Handle(handler, new ClaimsPrincipal(new ClaimsIdentity())));
    }
}
