using System.Security.Claims;
using AccountCommon.SharedModel;
using AccountServer.Controllers;
using AccountServer.Provider;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using DFCommonLib.Utils;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccountServer.Tests;

/// <summary>
/// Tests that reconfigure the process-wide DFServices provider must share this non-parallel collection.
/// </summary>
[CollectionDefinition(DFServicesCollection.Name, DisableParallelization = true)]
public class DFServicesCollection
{
    public const string Name = "DFServices";
}

[Collection(DFServicesCollection.Name)]
public class AccountControllerTests
{
    static AccountControllerTests()
    {
        // The DF base controller resolves services from DFServices in its constructor.
        DFServices.Create(new ServiceCollection());
    }

    private readonly IAccountProvider _provider = Substitute.For<IAccountProvider>();

    private AccountController Create(params string[] audiences)
    {
        var identity = new ClaimsIdentity(audiences.Select(a => new Claim("aud", a)), "test");
        var controller = new AccountController(_provider)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            }
        };
        return controller;
    }

    private void SetAdmin(bool value) =>
        _provider.IsAdminClient(Arg.Any<IEnumerable<string>>()).Returns(value);

    [Fact]
    public void LoginActions_Forward()
    {
        var c = Create();
        var login = new LoginData();
        var token = new LoginTokenData();
        var gc = new LoginGameCenterData();
        var create = new CreateAccountData();
        var expected = new AccountData();
        _provider.LoginAccount(login).Returns(expected);
        _provider.LoginAdmin(login).Returns(expected);
        _provider.LoginToken(token).Returns(expected);
        _provider.LoginGameCenter(gc).Returns(expected);
        _provider.CreateAccount(create).Returns(expected);

        Assert.Same(expected, c.LoginAuthFunction(login));
        Assert.Same(expected, c.LoginAccount(login));
        Assert.Same(expected, c.LoginAdmin(login));
        Assert.Same(expected, c.LoginToken(token));
        Assert.Same(expected, c.LoginGameCenter(gc));
        Assert.Same(expected, c.CreateAccount(create));
    }

    [Fact]
    public void ResetPassword_Forwards()
    {
        var c = Create();
        var ok = ReturnData.OKMessage();
        _provider.ResetPasswordWithEmail("a@b.c").Returns(ok);
        _provider.ResetPasswordWithCode("123", "a@b.c").Returns(ok);
        _provider.ResetPasswordWithToken("tok", "pw").Returns(ok);

        Assert.Same(ok, c.ResetPasswordWithEmail(new ResetPasswordDataEmail { emailAddress = "a@b.c" }));
        Assert.Same(ok, c.ResetPasswordWithCode(new ResetPasswordDataCode { code = "123", emailAddress = "a@b.c" }));
        Assert.Same(ok, c.ResetPasswordWithToken(new ResetPasswordDataToken { token = "tok", password = "pw" }));
    }

    [Fact]
    public void AdminActions_NotAuthorized_WhenNotAdminClient()
    {
        SetAdmin(false);
        var c = Create("Other");

        Assert.Equal(AccountData.ErrorCode.NotAuthorized, c.AdminSearchUsers(new AdminSearchUsersData()).errorCode);
        Assert.Equal(AccountData.ErrorCode.NotAuthorized, c.AdminGetUser(new AdminGetUserData()).errorCode);
        Assert.Equal(AccountData.ErrorCode.NotAuthorized, c.AdminUpdateUser(new AdminUpdateUserData()).errorCode);
        Assert.Equal(AccountData.ErrorCode.NotAuthorized, c.AdminSetPassword(new AdminSetPasswordData()).errorCode);
        _provider.DidNotReceive().AdminSearchUsers(Arg.Any<string>(), Arg.Any<uint>());
        _provider.DidNotReceive().AdminGetUser(Arg.Any<uint>());
        _provider.DidNotReceive().AdminUpdateUser(Arg.Any<AdminUpdateUserData>());
        _provider.DidNotReceive().AdminSetPassword(Arg.Any<AdminSetPasswordData>());
    }

    [Fact]
    public void AdminActions_NoAudClaims_PassesEmptyAudiences()
    {
        SetAdmin(false);
        var c = Create();
        c.AdminGetUser(new AdminGetUserData());
        _provider.Received().IsAdminClient(Arg.Is<IEnumerable<string>>(a => !a.Any()));
    }

    [Fact]
    public void AdminActions_Forward_WhenAdminClient()
    {
        SetAdmin(true);
        var c = Create("AccountWeb");
        var list = new AdminUserListData();
        var user = new AdminUserData();
        var upd = new AdminUpdateUserData();
        var pw = new AdminSetPasswordData();
        _provider.AdminSearchUsers("q", 4).Returns(list);
        _provider.AdminGetUser(7).Returns(user);
        _provider.AdminUpdateUser(upd).Returns(user);
        _provider.AdminSetPassword(pw).Returns(user);

        Assert.Same(list, c.AdminSearchUsers(new AdminSearchUsersData { query = "q", flags = 4 }));
        Assert.Same(user, c.AdminGetUser(new AdminGetUserData { id = 7 }));
        Assert.Same(user, c.AdminUpdateUser(upd));
        Assert.Same(user, c.AdminSetPassword(pw));
        _provider.Received().IsAdminClient(Arg.Is<IEnumerable<string>>(a => a.Contains("AccountWeb")));
    }

    [Fact]
    public void AdminActions_NullData_UsesDefaults()
    {
        SetAdmin(true);
        var c = Create("AccountWeb");
        c.AdminSearchUsers(null!);
        c.AdminGetUser(null!);
        _provider.Received().AdminSearchUsers(null, 0);
        _provider.Received().AdminGetUser(0);
    }

    [Fact]
    public void Version_ReturnsAppVersion()
    {
        Assert.Equal(Program.AppVersion, Create().Version());
    }
}
