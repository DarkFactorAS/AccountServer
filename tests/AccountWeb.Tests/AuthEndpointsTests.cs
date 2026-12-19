using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using AccountWeb.Controllers;
using AccountWeb.Providers;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace AccountWeb.Tests;

[Collection(LoggerCollection.Name)]
public class AuthEndpointsTests
{
    [Fact]
    public async Task Login_Success_SetsCookie_Me_Logout()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        var authed = await host.LoginAsync();

        var me = await authed.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Contains("Alice", await me.Content.ReadAsStringAsync());

        var logout = await authed.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    }

    [Fact]
    public async Task Login_Anonymous_LogoutIsAllowed()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        var r = await host.Client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    [Theory]
    [InlineData(null, "pw")]
    [InlineData("alice", null)]
    [InlineData("  ", "pw")]
    [InlineData("alice", "")]
    public async Task Login_InvalidInput_400(string? user, string? pw)
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        var r = await host.Client.PostAsJsonAsync("/api/auth/login", new { username = user, password = pw });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        await host.Accounts.DidNotReceiveWithAnyArgs().LoginAsync(default!, default!, default);
    }

    [Fact]
    public async Task Login_TooLong_400()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        var r = await host.Client.PostAsJsonAsync("/api/auth/login",
            new { username = new string('a', AuthEndpoints.MaxUsernameLength + 1), password = "pw" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Login_NoBody_400()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        var r = await AuthEndpoints.LoginAsync(null, host.Accounts, TestSettings.Helper(host.Settings), new DefaultHttpContext(), default);
        Assert.Equal(StatusCodes.Status400BadRequest, ((IStatusCodeHttpResult)r).StatusCode);
    }

    [Fact]
    public async Task Login_NoAdminsConfigured_503()
    {
        await using var host = new EndpointHost(TestSettings.Configured());
        var r = await host.Client.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "pw" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
    }

    [Fact]
    public async Task Login_InvalidCredentials_401()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        host.Accounts.LoginAsync("alice", "bad", Arg.Any<CancellationToken>()).Returns(
            new AccountResult(AccountResultStatus.InvalidCredentials, Error: "Invalid username or password.", LogReason: "wrong password"));
        var r = await host.Client.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "bad" });
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.DoesNotContain(r.Headers, h => h.Key == "Set-Cookie");
    }

    [Fact]
    public async Task Login_Unavailable_502()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        host.Accounts.LoginAsync(default!, default!, default).ReturnsForAnyArgs(new AccountResult(AccountResultStatus.Unavailable));
        var r = await host.Client.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "pw" });
        Assert.Equal(HttpStatusCode.BadGateway, r.StatusCode);
    }

    [Fact]
    public async Task Login_ValidAccountNotInAdminUsers_403()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        host.Accounts.LoginAsync("bob", "pw", Arg.Any<CancellationToken>())
            .Returns(new AccountResult(AccountResultStatus.Ok, "Bob", 2));
        var r = await host.Client.PostAsJsonAsync("/api/auth/login", new { username = "bob", password = "pw" });
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Unauthenticated_Is401()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/accounts")).StatusCode);
    }

    [Fact]
    public async Task AdminRemovedFromConfig_Is403()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        var authed = await host.LoginAsync();
        host.Settings.AdminUsers.Clear();
        host.Settings.AdminUsers.Add("someone-else");
        Assert.Equal(HttpStatusCode.Forbidden, (await authed.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await authed.GetAsync("/api/accounts")).StatusCode);
    }

    [Fact]
    public async Task Login_ControlCharactersInUsername_Handled()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        host.Accounts.LoginAsync(default!, default!, default).ReturnsForAnyArgs(
            new AccountResult(AccountResultStatus.InvalidCredentials, Error: "x"));
        var http = new DefaultHttpContext();
        var r = await AuthEndpoints.LoginAsync(
            new LoginRequest("al\r\nice" + new string('x', 90), "pw"), host.Accounts, TestSettings.Helper(host.Settings), http, default);
        Assert.Equal(401, ((IStatusCodeHttpResult)r).StatusCode);
        // Over-long (after cleaning) names are truncated in the log only.
        var r2 = await AuthEndpoints.LoginAsync(
            new LoginRequest(new string('y', 100), "pw"), host.Accounts, TestSettings.Helper(host.Settings), http, default);
        Assert.Equal(401, ((IStatusCodeHttpResult)r2).StatusCode);
    }

    [Fact]
    public void Me_ReturnsIdentityName()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Nick")], "t"));
        Assert.Equal(200, ((IStatusCodeHttpResult)AuthEndpoints.Me(user)).StatusCode);
        Assert.Equal(200, ((IStatusCodeHttpResult)AuthEndpoints.Me(new ClaimsPrincipal())).StatusCode);
    }
}
