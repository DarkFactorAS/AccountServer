using AccountClientModule.Client;
using AccountCommon.SharedModel;
using AccountWeb.Providers;
using DFCommonLib.Utils;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using EC = AccountCommon.SharedModel.AccountData.ErrorCode;

namespace AccountWeb.Tests;

[Collection(LoggerCollection.Name)]
public class AccountServiceTests
{
    private readonly IAccountClient _client = Substitute.For<IAccountClient>();

    private AccountService Create(object? settings) => new(_client, TestSettings.Helper(settings));

    private AccountService Configured() => Create(TestSettings.Configured());

    [Fact]
    public async Task NotConfigured_WhenSettingsMissing()
    {
        var r = await Create(null).LoginAsync("u", "p", default);
        Assert.Equal(AccountResultStatus.NotConfigured, r.Status);
        _client.DidNotReceiveWithAnyArgs().LoginAdmin(default!);
    }

    [Fact]
    public async Task NotConfigured_WhenAccountServerMissing()
    {
        var r = await Create(new AccountWebSettings()).GetUserAsync(1, default);
        Assert.Equal(AccountResultStatus.NotConfigured, r.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task NotConfigured_WhenEndpointBlank(string? endpoint)
    {
        var settings = new AccountWebSettings { AccountServer = new AccountServerSettings { Endpoint = endpoint } };
        var r = await Create(settings).SearchUsersAsync("q", 0, default);
        Assert.Equal(AccountResultStatus.NotConfigured, r.Status);
    }

    [Fact]
    public async Task Unavailable_WhenClientThrows()
    {
        _client.AdminGetUser(1).Throws(new InvalidOperationException("boom"));
        var r = await Configured().GetUserAsync(1, default);
        Assert.Equal(AccountResultStatus.Unavailable, r.Status);
    }

    [Fact]
    public async Task Unavailable_WhenClientReturnsNull()
    {
        _client.AdminGetUser(1).Returns((AdminUserData)null!);
        var r = await Configured().GetUserAsync(1, default);
        Assert.Equal(AccountResultStatus.Unavailable, r.Status);
    }

    [Fact]
    public async Task Cancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Configured().GetUserAsync(1, cts.Token));
    }

    [Fact]
    public async Task ClientOperationCanceled_Propagates()
    {
        _client.AdminGetUser(1).Throws(new OperationCanceledException());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Configured().GetUserAsync(1, default));
    }

    [Fact]
    public async Task SetsEndpointAndCredentials()
    {
        _client.AdminGetUser(1).Returns(new AdminUserData { id = 1 });
        await Configured().GetUserAsync(1, default);
        _client.Received(1).SetEndpoint("http://accountserver:8080");
        _client.Received(1).SetAuthCredentials("AccountWeb", "secret", "scope");
    }

    [Fact]
    public async Task NullCredentials_BecomeEmpty()
    {
        var settings = new AccountWebSettings { AccountServer = new AccountServerSettings { Endpoint = "http://x" } };
        _client.AdminGetUser(1).Returns(new AdminUserData());
        await Create(settings).GetUserAsync(1, default);
        _client.Received(1).SetAuthCredentials("", "", "");
    }

    [Fact]
    public async Task Login_Ok_UsesNickname_ElseUsername()
    {
        _client.LoginAdmin(Arg.Any<LoginData>()).Returns(
            new AccountData { id = 7, nickname = "Nick", errorCode = EC.OK },
            new AccountData { id = 8, nickname = " ", errorCode = EC.OK });
        var svc = Configured();
        var a = await svc.LoginAsync("user", "pw", default);
        var b = await svc.LoginAsync("user", "pw", default);
        Assert.Equal(AccountResultStatus.Ok, a.Status);
        Assert.Equal("Nick", a.Nickname);
        Assert.Equal(7u, a.AccountId);
        Assert.Equal("user", b.Nickname);
    }

    [Fact]
    public async Task Login_SendsEncryptedPassword()
    {
        LoginData? sent = null;
        _client.LoginAdmin(Arg.Do<LoginData>(d => sent = d)).Returns(new AccountData { errorCode = EC.OK });
        await Configured().LoginAsync("user", "plain-pw", default);
        Assert.NotNull(sent);
        Assert.Equal("user", sent!.username);
        Assert.NotEqual("plain-pw", sent.password);
        Assert.Equal(DFCrypt.EncryptInput("plain-pw"), sent.password);
    }

    [Theory]
    [InlineData(EC.UserDoesNotExist, AccountResultStatus.InvalidCredentials, "Invalid username or password.")]
    [InlineData(EC.WrongPassword, AccountResultStatus.InvalidCredentials, "Invalid username or password.")]
    [InlineData(EC.UserBlocked, AccountResultStatus.InvalidCredentials, "This account is blocked.")]
    [InlineData(EC.MustChangePassword, AccountResultStatus.InvalidCredentials, "You must change your password before you can log in.")]
    [InlineData(EC.NotAdmin, AccountResultStatus.Forbidden, "This account is not allowed to use AccountWeb.")]
    [InlineData(EC.TokenLoginError, AccountResultStatus.Unavailable, null)]
    [InlineData(EC.ErrorInData, AccountResultStatus.Unavailable, null)]
    public async Task Login_MapsErrorCodes(EC code, AccountResultStatus status, string? error)
    {
        _client.LoginAdmin(Arg.Any<LoginData>()).Returns(new AccountData { errorCode = code });
        var r = await Configured().LoginAsync("u", "p", default);
        Assert.Equal(status, r.Status);
        Assert.Equal(error, r.Error);
        Assert.NotNull(r.LogReason);
    }

    [Fact]
    public async Task CreateAccount_Success_AndPasswordEncrypted()
    {
        CreateAccountData? sent = null;
        _client.CreateAccount(Arg.Do<CreateAccountData>(d => sent = d))
            .Returns(new AccountData { id = 5, nickname = null, errorCode = EC.OK });
        var r = await Configured().CreateAccountAsync("u", "plain", "nick", null, default);
        Assert.Equal(AccountResultStatus.Ok, r.Status);
        Assert.Equal("nick", r.Nickname);
        Assert.Equal(5u, r.AccountId);
        Assert.Equal("", sent!.email);
        Assert.NotEqual("plain", sent.password);
    }

    [Fact]
    public async Task CreateAccount_ReturnsServerNickname()
    {
        _client.CreateAccount(Arg.Any<CreateAccountData>()).Returns(new AccountData { id = 5, nickname = "srv", errorCode = EC.OK });
        var r = await Configured().CreateAccountAsync("u", "p", "nick", "a@b.c", default);
        Assert.Equal("srv", r.Nickname);
    }

    [Fact]
    public async Task CreateAccount_Failure()
    {
        _client.CreateAccount(Arg.Any<CreateAccountData>())
            .Returns(new AccountData { errorCode = EC.UserAlreadyExist, errorMessage = "exists" });
        var r = await Configured().CreateAccountAsync("u", "p", "n", null, default);
        Assert.Equal(AccountResultStatus.AlreadyExists, r.Status);
        Assert.Equal("exists", r.Error);
    }

    [Fact]
    public async Task Search_Success_NullUsersBecomeEmpty()
    {
        _client.AdminSearchUsers("", 2u).Returns(new AdminUserListData { users = null!, errorCode = EC.OK });
        var r = await Configured().SearchUsersAsync(null, 2, default);
        Assert.Equal(AccountResultStatus.Ok, r.Status);
        Assert.NotNull(r.Users);
        Assert.Empty(r.Users!);
    }

    [Fact]
    public async Task Search_Success_ReturnsUsers()
    {
        _client.AdminSearchUsers("q", 0u).Returns(new AdminUserListData
        {
            users = [new AdminUserData { id = 1 }, new AdminUserData { id = 2 }],
            errorCode = EC.OK,
        });
        var r = await Configured().SearchUsersAsync("q", 0, default);
        Assert.Equal(2, r.Users!.Count);
    }

    [Fact]
    public async Task Search_Failure()
    {
        _client.AdminSearchUsers("q", 0u).Returns(new AdminUserListData { errorCode = EC.NotAuthorized, errorMessage = "no" });
        var r = await Configured().SearchUsersAsync("q", 0, default);
        Assert.Equal(AccountResultStatus.NotAllowed, r.Status);
    }

    [Fact]
    public async Task GetUser_Success()
    {
        _client.AdminGetUser(3).Returns(new AdminUserData { id = 3, nickname = "n", errorCode = EC.OK });
        var r = await Configured().GetUserAsync(3, default);
        Assert.Equal(AccountResultStatus.Ok, r.Status);
        Assert.Equal("n", r.Nickname);
        Assert.Equal(3u, r.User!.id);
    }

    [Fact]
    public async Task GetUser_NotFound()
    {
        _client.AdminGetUser(3).Returns(new AdminUserData { errorCode = EC.UserDoesNotExist });
        var r = await Configured().GetUserAsync(3, default);
        Assert.Equal(AccountResultStatus.NotFound, r.Status);
    }

    [Fact]
    public async Task UpdateUser_Success_AndNullEmail()
    {
        AdminUpdateUserData? sent = null;
        _client.AdminUpdateUser(Arg.Do<AdminUpdateUserData>(d => sent = d))
            .Returns(new AdminUserData { id = 4, errorCode = EC.OK });
        var r = await Configured().UpdateUserAsync(4, "nick", null, 1, default);
        Assert.Equal(AccountResultStatus.Ok, r.Status);
        Assert.Equal(4u, sent!.id);
        Assert.Equal("nick", sent.nickname);
        Assert.Equal("", sent.email);
        Assert.Equal(1u, sent.flags);
    }

    [Fact]
    public async Task UpdateUser_Failure()
    {
        _client.AdminUpdateUser(Arg.Any<AdminUpdateUserData>()).Returns(new AdminUserData { errorCode = EC.NicknameAlreadyExist });
        var r = await Configured().UpdateUserAsync(4, "nick", "e", null, default);
        Assert.Equal(AccountResultStatus.AlreadyExists, r.Status);
    }

    [Fact]
    public async Task SetPassword_Success_SendsEncrypted()
    {
        string? sent = null;
        _client.AdminSetPassword(9, Arg.Do<string>(p => sent = p)).Returns(new AdminUserData { id = 9, errorCode = EC.OK });
        var r = await Configured().SetPasswordAsync(9, "plain-pw", default);
        Assert.Equal(AccountResultStatus.Ok, r.Status);
        Assert.NotEqual("plain-pw", sent);
        Assert.Equal(DFCrypt.EncryptInput("plain-pw"), sent);
    }

    [Fact]
    public async Task SetPassword_Failure()
    {
        _client.AdminSetPassword(9, Arg.Any<string>()).Returns(new AdminUserData { errorCode = EC.PasswordInvalidLength });
        var r = await Configured().SetPasswordAsync(9, "x", default);
        Assert.Equal(AccountResultStatus.InvalidInput, r.Status);
    }

    [Theory]
    [InlineData(EC.UserDoesNotExist, AccountResultStatus.NotFound)]
    [InlineData(EC.UserAlreadyExist, AccountResultStatus.AlreadyExists)]
    [InlineData(EC.NicknameAlreadyExist, AccountResultStatus.AlreadyExists)]
    [InlineData(EC.ErrorInData, AccountResultStatus.InvalidInput)]
    [InlineData(EC.InvalidUsername, AccountResultStatus.InvalidInput)]
    [InlineData(EC.UsernameInvalidCharacters, AccountResultStatus.InvalidInput)]
    [InlineData(EC.NicknameInvalidCharacters, AccountResultStatus.InvalidInput)]
    [InlineData(EC.PasswordInvalidLength, AccountResultStatus.InvalidInput)]
    [InlineData(EC.PasswordInvalidCharacters, AccountResultStatus.InvalidInput)]
    [InlineData(EC.NotValidEmail, AccountResultStatus.InvalidInput)]
    [InlineData(EC.NicknameAndUsernameEqual, AccountResultStatus.InvalidInput)]
    [InlineData(EC.NotAuthorized, AccountResultStatus.NotAllowed)]
    [InlineData(EC.TokenLoginError, AccountResultStatus.Unavailable)]
    [InlineData(EC.WrongPassword, AccountResultStatus.Unavailable)]
    public async Task Failure_MapsCodeGroups(EC code, AccountResultStatus expected)
    {
        _client.AdminGetUser(1).Returns(new AdminUserData { errorCode = code, errorMessage = "msg" });
        var r = await Configured().GetUserAsync(1, default);
        Assert.Equal(expected, r.Status);
        Assert.Equal("msg", r.Error);
    }
}
