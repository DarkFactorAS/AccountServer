using AccountClientModule.Client;
using AccountClientModule.Provider;
using AccountClientModule.RestClient;
using AccountCommon.SharedModel;
using DFCommonLib.HttpApi;
using DFCommonLib.HttpApi.OAuth2;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using NSubstitute;

namespace AccountClient.Tests;

public class AccountClientTests
{
    private readonly IAccountRestClient _rest = Substitute.For<IAccountRestClient>();
    private readonly IAccountSessionProvider _session = Substitute.For<IAccountSessionProvider>();
    private readonly AccountClientModule.Client.AccountClient _client;

    public AccountClientTests()
    {
        _client = new AccountClientModule.Client.AccountClient(_rest, _session);
    }

    private static WebAPIData Ok(object o) => new WebAPIData(0, JsonConvert.SerializeObject(o));
    private static WebAPIData Fail(AccountData.ErrorCode c, string m) => new WebAPIData((int)c, m);

    [Fact]
    public void SetAuthCredentials_PassesCredentials()
    {
        _client.SetAuthCredentials("id", "secret", "scope");
        _rest.Received(1).SetAuthClient(Arg.Is<OAuth2ClientData>(d => d.ClientId == "id" && d.ClientSecret == "secret" && d.Scope == "scope"));
    }

    [Fact]
    public void LoginAccount_Ok_ReturnsData()
    {
        var input = new LoginData { username = "u", password = "p" };
        _rest.LoginAccount(input).Returns(Ok(new AccountData(5, "nick", "tok", 2)));
        var r = _client.LoginAccount(input);
        Assert.Equal(5u, r.id);
        Assert.Equal("nick", r.nickname);
        Assert.Equal("tok", r.token);
        Assert.Equal(AccountData.ErrorCode.OK, r.errorCode);
    }

    [Fact]
    public void LoginAccount_Error_MapsCodeAndMessage()
    {
        _rest.LoginAccount(Arg.Any<LoginData>()).Returns(Fail(AccountData.ErrorCode.WrongPassword, "bad"));
        var r = _client.LoginAccount(new LoginData());
        Assert.Equal(AccountData.ErrorCode.WrongPassword, r.errorCode);
        Assert.Equal("bad", r.errorMessage);
    }

    [Fact]
    public void LoginAdmin_Ok_ReturnsData()
    {
        _rest.LoginAdmin(Arg.Any<LoginData>()).Returns(Ok(new AccountData(1, "adm", "t", 4)));
        Assert.Equal("adm", _client.LoginAdmin(new LoginData()).nickname);
    }

    [Fact]
    public void LoginAdmin_Error_MapsCodeAndMessage()
    {
        _rest.LoginAdmin(Arg.Any<LoginData>()).Returns(Fail(AccountData.ErrorCode.NotAdmin, "no"));
        var r = _client.LoginAdmin(new LoginData());
        Assert.Equal(AccountData.ErrorCode.NotAdmin, r.errorCode);
        Assert.Equal("no", r.errorMessage);
    }

    [Fact]
    public void LoginToken_Ok_ReturnsData()
    {
        _rest.LoginToken(Arg.Any<LoginTokenData>()).Returns(Ok(new AccountData(2, "n", "t", 0)));
        Assert.Equal(2u, _client.LoginToken(new LoginTokenData { token = "t" }).id);
    }

    [Fact]
    public void LoginToken_Error_MapsCodeAndMessage()
    {
        _rest.LoginToken(Arg.Any<LoginTokenData>()).Returns(Fail(AccountData.ErrorCode.TokenLoginError, "tok"));
        var r = _client.LoginToken(new LoginTokenData());
        Assert.Equal(AccountData.ErrorCode.TokenLoginError, r.errorCode);
        Assert.Equal("tok", r.errorMessage);
    }

    [Fact]
    public void LoginGameCenter_Ok_ReturnsData()
    {
        var input = new LoginGameCenterData { nickname = "n", username = "u", password = "p" };
        _rest.LoginGameCenter(input).Returns(Ok(new AccountData(3, "n", "t", 0)));
        Assert.Equal(3u, _client.LoginGameCenter(input).id);
    }

    [Fact]
    public void LoginGameCenter_Error_MapsCodeAndMessage()
    {
        _rest.LoginGameCenter(Arg.Any<LoginGameCenterData>()).Returns(Fail(AccountData.ErrorCode.UserBlocked, "blk"));
        var r = _client.LoginGameCenter(new LoginGameCenterData { nickname = "n", username = "u", password = "p" });
        Assert.Equal(AccountData.ErrorCode.UserBlocked, r.errorCode);
        Assert.Equal("blk", r.errorMessage);
    }

    [Fact]
    public async Task LoginGameCenter_NullData_ReturnsErrorInData()
    {
        var r = _client.LoginGameCenter(null!);
        Assert.Equal(AccountData.ErrorCode.ErrorInData, r.errorCode);
        await _rest.DidNotReceive().LoginGameCenter(Arg.Any<LoginGameCenterData>());
    }

    [Theory]
    [InlineData("", "u", "p")]
    [InlineData("  ", "u", "p")]
    [InlineData("n", "", "p")]
    [InlineData("n", " ", "p")]
    [InlineData("n", "u", "")]
    [InlineData("n", "u", null)]
    public async Task LoginGameCenter_BlankField_ReturnsErrorInData(string nick, string user, string? pass)
    {
        var r = _client.LoginGameCenter(new LoginGameCenterData { nickname = nick, username = user, password = pass! });
        Assert.Equal(AccountData.ErrorCode.ErrorInData, r.errorCode);
        Assert.False(string.IsNullOrEmpty(r.errorMessage));
        await _rest.DidNotReceive().LoginGameCenter(Arg.Any<LoginGameCenterData>());
    }

    [Fact]
    public void CreateAccount_Ok_ReturnsData()
    {
        _rest.CreateAccount(Arg.Any<CreateAccountData>()).Returns(Ok(new AccountData(9, "new", "t", 0)));
        Assert.Equal(9u, _client.CreateAccount(new CreateAccountData()).id);
    }

    [Fact]
    public void CreateAccount_Error_MapsCodeAndMessage()
    {
        _rest.CreateAccount(Arg.Any<CreateAccountData>()).Returns(Fail(AccountData.ErrorCode.UserAlreadyExist, "dup"));
        var r = _client.CreateAccount(new CreateAccountData());
        Assert.Equal(AccountData.ErrorCode.UserAlreadyExist, r.errorCode);
        Assert.Equal("dup", r.errorMessage);
    }

    [Fact]
    public void ResetPasswordWithEmail_Ok_ReturnsData()
    {
        _rest.ResetPasswordWithEmail("a@b.c").Returns(Ok(ReturnData.OKMessage("sent")));
        var r = _client.ResetPasswordWithEmail("a@b.c");
        Assert.Equal(0, r.errorCode);
        Assert.Equal("sent", r.message);
    }

    [Fact]
    public void ResetPasswordWithEmail_Error_MapsCodeAndMessage()
    {
        _rest.ResetPasswordWithEmail(Arg.Any<string>()).Returns(new WebAPIData((int)ReturnData.ReturnCode.NotValidEmail, "bad mail"));
        var r = _client.ResetPasswordWithEmail("x");
        Assert.Equal((int)ReturnData.ReturnCode.NotValidEmail, r.errorCode);
        Assert.Equal("bad mail", r.message);
    }

    [Fact]
    public void ResetPasswordWithCode_Ok_ReturnsData()
    {
        _rest.ResetPasswordWithCode("123", "a@b.c").Returns(Ok(ReturnData.OKMessage("code ok")));
        var r = _client.ResetPasswordWithCode("123", "a@b.c");
        Assert.Equal(0, r.errorCode);
        Assert.Equal("code ok", r.message);
    }

    [Fact]
    public void ResetPasswordWithCode_Error_MapsCodeAndMessage()
    {
        _rest.ResetPasswordWithCode(Arg.Any<string>(), Arg.Any<string>()).Returns(new WebAPIData((int)ReturnData.ReturnCode.SessionTimedOut, "late"));
        var r = _client.ResetPasswordWithCode("1", "e");
        Assert.Equal((int)ReturnData.ReturnCode.SessionTimedOut, r.errorCode);
        Assert.Equal("late", r.message);
    }

    [Fact]
    public void ResetPasswordWithToken_Ok_ReturnsData()
    {
        _rest.ResetPasswordWithToken("t", "pw").Returns(Ok(ReturnData.OKMessage("changed")));
        var r = _client.ResetPasswordWithToken("t", "pw");
        Assert.Equal(0, r.errorCode);
        Assert.Equal("changed", r.message);
    }

    [Fact]
    public void ResetPasswordWithToken_Error_MapsCodeAndMessage()
    {
        _rest.ResetPasswordWithToken(Arg.Any<string>(), Arg.Any<string>()).Returns(new WebAPIData((int)ReturnData.ReturnCode.TokenLoginError, "tokerr"));
        var r = _client.ResetPasswordWithToken("t", "p");
        Assert.Equal((int)ReturnData.ReturnCode.TokenLoginError, r.errorCode);
        Assert.Equal("tokerr", r.message);
    }

    [Fact]
    public void AdminSearchUsers_Query_ForwardsFlagsZero()
    {
        _rest.AdminSearchUsers(Arg.Any<AdminSearchUsersData>())
            .Returns(Ok(new AdminUserListData { users = { new AdminUserData { id = 1, username = "bob" } } }));
        var r = _client.AdminSearchUsers("bob");
        Assert.Single(r.users);
        Assert.Equal("bob", r.users[0].username);
        _rest.Received(1).AdminSearchUsers(Arg.Is<AdminSearchUsersData>(d => d.query == "bob" && d.flags == 0));
    }

    [Fact]
    public void AdminSearchUsers_NullQuery_BecomesEmptyString()
    {
        _rest.AdminSearchUsers(Arg.Any<AdminSearchUsersData>()).Returns(Ok(new AdminUserListData()));
        _client.AdminSearchUsers(null!, 6);
        _rest.Received(1).AdminSearchUsers(Arg.Is<AdminSearchUsersData>(d => d.query == "" && d.flags == 6));
    }

    [Fact]
    public void AdminSearchUsers_Error_MapsCodeAndMessage()
    {
        _rest.AdminSearchUsers(Arg.Any<AdminSearchUsersData>()).Returns(Fail(AccountData.ErrorCode.NotAuthorized, "denied"));
        var r = _client.AdminSearchUsers("q");
        Assert.Equal(AccountData.ErrorCode.NotAuthorized, r.errorCode);
        Assert.Equal("denied", r.errorMessage);
        Assert.Empty(r.users);
    }

    [Fact]
    public void AdminSearchUsers_NullMessage_ReturnsEmptyResponseError()
    {
        _rest.AdminSearchUsers(Arg.Any<AdminSearchUsersData>()).Returns(new WebAPIData(0, "null"));
        var r = _client.AdminSearchUsers("q");
        Assert.Equal(AccountData.ErrorCode.ErrorInData, r.errorCode);
        Assert.StartsWith("Empty response", r.errorMessage);
    }

    [Fact]
    public void AdminGetUser_Ok_ReturnsData()
    {
        _rest.AdminGetUser(Arg.Any<AdminGetUserData>()).Returns(Ok(new AdminUserData { id = 7, username = "u7" }));
        var r = _client.AdminGetUser(7);
        Assert.Equal("u7", r.username);
        _rest.Received(1).AdminGetUser(Arg.Is<AdminGetUserData>(d => d.id == 7));
    }

    [Fact]
    public void AdminGetUser_Error_MapsCodeAndMessage()
    {
        _rest.AdminGetUser(Arg.Any<AdminGetUserData>()).Returns(Fail(AccountData.ErrorCode.UserDoesNotExist, "none"));
        var r = _client.AdminGetUser(1);
        Assert.Equal(AccountData.ErrorCode.UserDoesNotExist, r.errorCode);
        Assert.Equal("none", r.errorMessage);
    }

    [Fact]
    public void AdminUpdateUser_Ok_ReturnsData()
    {
        var input = new AdminUpdateUserData { id = 3, nickname = "nn", email = "e@e.e" };
        _rest.AdminUpdateUser(input).Returns(Ok(new AdminUserData { id = 3, nickname = "nn" }));
        Assert.Equal("nn", _client.AdminUpdateUser(input).nickname);
    }

    [Fact]
    public void AdminUpdateUser_Error_MapsCodeAndMessage()
    {
        _rest.AdminUpdateUser(Arg.Any<AdminUpdateUserData>()).Returns(Fail(AccountData.ErrorCode.NicknameAlreadyExist, "taken"));
        var r = _client.AdminUpdateUser(new AdminUpdateUserData());
        Assert.Equal(AccountData.ErrorCode.NicknameAlreadyExist, r.errorCode);
        Assert.Equal("taken", r.errorMessage);
    }

    [Fact]
    public void AdminSetPassword_Ok_ReturnsData()
    {
        _rest.AdminSetPassword(Arg.Any<AdminSetPasswordData>()).Returns(Ok(new AdminUserData { id = 4 }));
        var r = _client.AdminSetPassword(4, "enc");
        Assert.Equal(4u, r.id);
        _rest.Received(1).AdminSetPassword(Arg.Is<AdminSetPasswordData>(d => d.id == 4 && d.password == "enc"));
    }

    [Fact]
    public void AdminSetPassword_Error_MapsCodeAndMessage()
    {
        _rest.AdminSetPassword(Arg.Any<AdminSetPasswordData>()).Returns(Fail(AccountData.ErrorCode.PasswordInvalidLength, "len"));
        var r = _client.AdminSetPassword(1, "x");
        Assert.Equal(AccountData.ErrorCode.PasswordInvalidLength, r.errorCode);
        Assert.Equal("len", r.errorMessage);
    }

    [Fact]
    public void SetupService_RegistersServices()
    {
        var services = new ServiceCollection();
        AccountClientModule.Client.AccountClient.SetupService(services);

        Assert.Contains(services, d => d.ServiceType == typeof(IAccountRestClient) && d.ImplementationType == typeof(AccountRestClient));
        Assert.Contains(services, d => d.ServiceType == typeof(IAccountClient) && d.ImplementationType == typeof(AccountClientModule.Client.AccountClient));
        Assert.Contains(services, d => d.ServiceType == typeof(IAccountSessionProvider) && d.ImplementationType == typeof(AccountSessionProvider));
    }
}
