using System.Net;
using System.Security.Cryptography;
using AccountCommon.SharedModel;
using AccountServer.Model;
using AccountServer.Provider;
using AccountServer.Repository;
using DarkFactor.MailClient;
using DFCommonLib.Config;
using DFCommonLib.Logger;
using DFCommonLib.Utils;
using Microsoft.AspNetCore.Cryptography.KeyDerivation;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace AccountServer.Tests;

public class AccountProviderTests
{
    private readonly IAccountRepository _repo = Substitute.For<IAccountRepository>();
    private readonly IAccountSessionProvider _session = Substitute.For<IAccountSessionProvider>();
    private readonly IMailClient _mail = Substitute.For<IMailClient>();
    private readonly IDFLogger<AccountProvider> _logger = Substitute.For<IDFLogger<AccountProvider>>();
    private readonly IHttpContextAccessor _accessor = Substitute.For<IHttpContextAccessor>();
    private readonly AccountConfig _config = new()
    {
        LoginTokenHistoryExpirationDays = 30,
        mailServer = new MailServer
        {
            ServerAddress = "http://mail",
            SenderName = "s",
            SenderEmail = "s@x.y",
            EmailSubject = "subj",
            EmailBody = "Code {0} for {1}"
        },
        AdminClients = new List<string> { "Admin1" }
    };

    private static readonly byte[] Salt = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray();
    private const string GoodPassword = "Passw0rdOk";

    private AccountProvider Create(AccountConfig? config = null, bool nullAccessor = false)
    {
        var helper = Substitute.For<IConfigurationHelper>();
        helper.Settings.Returns(config ?? _config);
        _repo.SaveToken(Arg.Any<uint>(), Arg.Any<string>()).Returns(ci => ci.ArgAt<string>(1));
        return new AccountProvider(_repo, _session, _mail, helper, _logger, nullAccessor ? null! : _accessor);
    }

    private static string Hash(string password, byte[] salt) =>
        Convert.ToBase64String(KeyDerivation.Pbkdf2(password, salt, KeyDerivationPrf.HMACSHA1, 10000, 32));

    private static InternalAccountData Account(uint flags = 0, uint id = 5) => new()
    {
        id = id,
        nickname = "nick",
        username = "user",
        email = "u@x.y",
        salt = Salt,
        password = Hash(GoodPassword, Salt),
        flags = flags
    };

    private static string Enc(string p) => DFCrypt.EncryptInput(p);

    private static LoginData Login(string pw = GoodPassword) =>
        new() { username = "user", password = Enc(pw) };

    // ---- constructor / ping ----

    [Fact]
    public void Constructor_WithMailServer_SetsEndpoint()
    {
        Create();
        _mail.Received(1).SetEndpoint("http://mail");
    }

    [Fact]
    public void Constructor_WithoutMailServer_DoesNotSetEndpoint()
    {
        Create(new AccountConfig());
        _mail.DidNotReceive().SetEndpoint(Arg.Any<string>());
    }

    [Fact]
    public void Constructor_NonAccountConfig_DoesNotSetEndpoint()
    {
        var helper = Substitute.For<IConfigurationHelper>();
        helper.Settings.Returns(new AppSettings());
        new AccountProvider(_repo, _session, _mail, helper, _logger);
        _mail.DidNotReceive().SetEndpoint(Arg.Any<string>());
    }

    [Fact]
    public void PingServer_ReturnsPong() => Assert.Equal("PONG", Create().PingServer());

    // ---- CreateAccount ----

    private static CreateAccountData NewAccount(string nick = "nick", string user = "user", string pw = GoodPassword, string? email = "a@b.c") =>
        new() { nickname = nick, username = user, password = Enc(pw), email = email! };

    [Fact]
    public void CreateAccount_Null() =>
        Assert.Equal(AccountData.ErrorCode.ErrorInData, Create().CreateAccount(null!).errorCode);

    [Fact]
    public void CreateAccount_NicknameEmpty() =>
        Assert.Equal(AccountData.ErrorCode.ErrorInData, Create().CreateAccount(NewAccount(nick: "")).errorCode);

    [Fact]
    public void CreateAccount_NicknameInvalid() =>
        Assert.Equal(AccountData.ErrorCode.NicknameInvalidCharacters, Create().CreateAccount(NewAccount(nick: "a b!")).errorCode);

    [Fact]
    public void CreateAccount_NicknameTaken()
    {
        _repo.GetAccountWithNickname("nick").Returns(Account());
        Assert.Equal(AccountData.ErrorCode.NicknameAlreadyExist, Create().CreateAccount(NewAccount()).errorCode);
    }

    [Fact]
    public void CreateAccount_UsernameEmpty() =>
        Assert.Equal(AccountData.ErrorCode.ErrorInData, Create().CreateAccount(NewAccount(user: "")).errorCode);

    [Fact]
    public void CreateAccount_UsernameInvalidStart() =>
        Assert.Equal(AccountData.ErrorCode.UsernameInvalidCharacters, Create().CreateAccount(NewAccount(user: "!bad")).errorCode);

    [Fact]
    public void CreateAccount_UsernameTaken()
    {
        _repo.GetAccountWithUsername("user").Returns(Account());
        Assert.Equal(AccountData.ErrorCode.UserAlreadyExist, Create().CreateAccount(NewAccount()).errorCode);
    }

    [Fact]
    public void CreateAccount_NicknameEqualsUsername() =>
        Assert.Equal(AccountData.ErrorCode.NicknameAndUsernameEqual, Create().CreateAccount(NewAccount(nick: "same", user: "same")).errorCode);

    [Theory]
    [InlineData("", AccountData.ErrorCode.ErrorInData)]
    [InlineData("short", AccountData.ErrorCode.PasswordInvalidLength)]
    [InlineData("waytoolongpassword12345", AccountData.ErrorCode.PasswordInvalidLength)]
    [InlineData("bad pass word", AccountData.ErrorCode.PasswordInvalidCharacters)]
    public void CreateAccount_PasswordInvalid(string pw, AccountData.ErrorCode expected)
    {
        var data = NewAccount();
        data.password = pw.Length == 0 ? "" : Enc(pw);
        Assert.Equal(expected, Create().CreateAccount(data).errorCode);
    }

    [Fact]
    public void CreateAccount_RepositoryReturnsNull()
    {
        var result = Create().CreateAccount(NewAccount());
        Assert.Equal(AccountData.ErrorCode.ErrorInData, result.errorCode);
    }

    [Fact]
    public void CreateAccount_Success_NullEmailBecomesEmpty()
    {
        CreateAccountData? captured = null;
        _repo.CreateAccount(Arg.Do<CreateAccountData>(d => captured = d), Arg.Any<byte[]>(), AccountLoginType.DarkFactor)
            .Returns(Account(id: 9));
        var result = Create().CreateAccount(NewAccount(email: null));

        Assert.Equal(AccountData.ErrorCode.OK, result.errorCode);
        Assert.Equal(9u, result.id);
        Assert.False(string.IsNullOrEmpty(result.token));
        Assert.Equal("", captured!.email);
        _repo.Received().PurgeOldTokens(9, 30);
    }

    // ---- LoginAccount / LoginAdmin ----

    public static IEnumerable<object[]> Logins()
    {
        yield return new object[] { false };
        yield return new object[] { true };
    }

    private AccountData DoLogin(bool admin, LoginData data)
    {
        var p = Create();
        return admin ? p.LoginAdmin(data) : p.LoginAccount(data);
    }

    [Theory, MemberData(nameof(Logins))]
    public void Login_InvalidData(bool admin)
    {
        Assert.Equal(AccountData.ErrorCode.ErrorInData, DoLogin(admin, null!).errorCode);
        Assert.Equal(AccountData.ErrorCode.ErrorInData, DoLogin(admin, new LoginData { username = "", password = "x" }).errorCode);
        Assert.Equal(AccountData.ErrorCode.ErrorInData, DoLogin(admin, new LoginData { username = "u", password = "" }).errorCode);
    }

    [Theory, MemberData(nameof(Logins))]
    public void Login_UnknownUser(bool admin) =>
        Assert.Equal(AccountData.ErrorCode.UserDoesNotExist, DoLogin(admin, Login()).errorCode);

    [Theory, MemberData(nameof(Logins))]
    public void Login_WrongPassword(bool admin)
    {
        _repo.GetAccountWithUsername("user").Returns(Account((uint)UserFlags.Admin));
        Assert.Equal(AccountData.ErrorCode.WrongPassword, DoLogin(admin, Login("Different1")).errorCode);
    }

    [Theory, MemberData(nameof(Logins))]
    public void Login_Blocked(bool admin)
    {
        _repo.GetAccountWithUsername("user").Returns(Account((uint)UserFlags.Blocked));
        Assert.Equal(AccountData.ErrorCode.UserBlocked, DoLogin(admin, Login()).errorCode);
    }

    [Theory, MemberData(nameof(Logins))]
    public void Login_MustChangePassword(bool admin)
    {
        _repo.GetAccountWithUsername("user").Returns(Account((uint)UserFlags.MustChangePassword));
        Assert.Equal(AccountData.ErrorCode.MustChangePassword, DoLogin(admin, Login()).errorCode);
    }

    [Fact]
    public void LoginAdmin_NotAdmin()
    {
        _repo.GetAccountWithUsername("user").Returns(Account());
        Assert.Equal(AccountData.ErrorCode.NotAdmin, DoLogin(true, Login()).errorCode);
    }

    [Fact]
    public void LoginAccount_NonAdminSucceeds()
    {
        _repo.GetAccountWithUsername("user").Returns(Account());
        var r = DoLogin(false, Login());
        Assert.Equal(AccountData.ErrorCode.OK, r.errorCode);
        _repo.Received().UpdateLastLogin(5);
    }

    [Fact]
    public void LoginAdmin_Success()
    {
        _repo.GetAccountWithUsername("user").Returns(Account((uint)UserFlags.Admin));
        var r = DoLogin(true, Login());
        Assert.Equal(AccountData.ErrorCode.OK, r.errorCode);
        Assert.Equal(5u, r.id);
        _repo.Received().UpdateLastLogin(5);
    }

    // ---- LoginToken ----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void LoginToken_NullOrEmpty(string? token)
    {
        var data = token == null ? null : new LoginTokenData { token = token };
        Assert.Equal(AccountData.ErrorCode.UserDoesNotExist, Create().LoginToken(data!).errorCode);
    }

    [Fact]
    public void LoginToken_Unknown() =>
        Assert.Equal(AccountData.ErrorCode.UserDoesNotExist, Create().LoginToken(new LoginTokenData { token = "x" }).errorCode);

    [Fact]
    public void LoginToken_Refused()
    {
        _repo.GetAccountWithToken("x").Returns(Account((uint)UserFlags.Blocked));
        Assert.Equal(AccountData.ErrorCode.UserBlocked, Create().LoginToken(new LoginTokenData { token = "x" }).errorCode);
    }

    [Fact]
    public void LoginToken_Success()
    {
        _repo.GetAccountWithToken("x").Returns(Account());
        var r = Create().LoginToken(new LoginTokenData { token = "x" });
        Assert.Equal(AccountData.ErrorCode.OK, r.errorCode);
        _repo.Received().UpdateLastLogin(5);
    }

    // ---- LoginGameCenter ----

    private static LoginGameCenterData GC() =>
        new() { username = "user", nickname = "nick", password = Enc(GoodPassword) };

    [Fact]
    public void GameCenter_InvalidData()
    {
        var p = Create();
        Assert.Equal(AccountData.ErrorCode.ErrorInData, p.LoginGameCenter(null!).errorCode);
        Assert.Equal(AccountData.ErrorCode.ErrorInData, p.LoginGameCenter(new LoginGameCenterData { username = " ", nickname = "n", password = "p" }).errorCode);
        Assert.Equal(AccountData.ErrorCode.ErrorInData, p.LoginGameCenter(new LoginGameCenterData { username = "u", nickname = " ", password = "p" }).errorCode);
        Assert.Equal(AccountData.ErrorCode.ErrorInData, p.LoginGameCenter(new LoginGameCenterData { username = "u", nickname = "n", password = " " }).errorCode);
    }

    [Fact]
    public void GameCenter_ExistingUser_Success()
    {
        _repo.GetAccountWithUsername("user").Returns(Account());
        var r = Create().LoginGameCenter(GC());
        Assert.Equal(AccountData.ErrorCode.OK, r.errorCode);
        _repo.Received().UpdateLastLogin(5);
    }

    [Fact]
    public void GameCenter_ExistingUser_Refused()
    {
        _repo.GetAccountWithUsername("user").Returns(Account((uint)UserFlags.Blocked));
        Assert.Equal(AccountData.ErrorCode.UserBlocked, Create().LoginGameCenter(GC()).errorCode);
    }

    [Fact]
    public void GameCenter_NewAccount()
    {
        _repo.CreateAccount(Arg.Any<CreateAccountData>(), Arg.Any<byte[]>(), AccountLoginType.GameCenter).Returns(Account(id: 11));
        var r = Create().LoginGameCenter(GC());
        Assert.Equal(AccountData.ErrorCode.OK, r.errorCode);
        Assert.Equal(11u, r.id);
    }

    [Fact]
    public void GameCenter_CreationFails() =>
        Assert.Equal(AccountData.ErrorCode.ErrorInData, Create().LoginGameCenter(GC()).errorCode);

    // ---- RemoteIp / ForLog ----

    [Fact]
    public void RemoteIp_WithAddress_IsLogged()
    {
        var ctx = new DefaultHttpContext();
        ctx.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");
        _accessor.HttpContext.Returns(ctx);
        Create().LoginAccount(Login());
        _logger.Received().LogWarning(Arg.Is<string>(s => s.Contains("10.1.2.3")));
    }

    [Fact]
    public void RemoteIp_NoContext_IsUnknown()
    {
        Create(nullAccessor: true).LoginAccount(Login());
        _logger.Received().LogWarning(Arg.Is<string>(s => s.Contains("unknown")));
    }

    [Fact]
    public void ForLog_DropsControlCharsAndTruncates()
    {
        var name = "a\r\nb" + new string('x', 200);
        Create().LoginAccount(new LoginData { username = name, password = "" });
        _logger.Received().LogWarning(Arg.Is<string>(s =>
            s.Contains("'ab" + new string('x', 98) + "'") && !s.Contains('\n') && !s.Contains('\r')));
    }

    // ---- reset password ----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ResetWithEmail_Empty(string? email) =>
        Assert.Equal((int)ReturnData.ReturnCode.NotValidEmail, Create().ResetPasswordWithEmail(email!).errorCode);

    [Fact]
    public void ResetWithEmail_Unknown()
    {
        var r = Create().ResetPasswordWithEmail("a@b.c");
        Assert.Equal((int)ReturnData.ReturnCode.OK, r.errorCode);
        Assert.Contains("Unknown user", r.message);
    }

    [Fact]
    public void ResetWithEmail_Known()
    {
        _repo.GetAccountWithEmail("u@x.y").Returns(Account());
        var r = Create().ResetPasswordWithEmail("u@x.y");
        Assert.Equal((int)ReturnData.ReturnCode.OK, r.errorCode);
        _session.Received().SetAccountId(5);
        _session.Received().SetAccountCode("1234");
    }

    [Theory]
    [InlineData("9999")]
    [InlineData(null)]
    public void ResetWithCode_MismatchOrNull(string? stored)
    {
        _session.GetAccountCode().Returns(stored!);
        Assert.Equal((int)ReturnData.ReturnCode.SessionTimedOut, Create().ResetPasswordWithCode("1234", "e").errorCode);
        Assert.Equal((int)ReturnData.ReturnCode.SessionTimedOut, Create().ResetPasswordWithCode(null!, "e").errorCode);
    }

    [Fact]
    public void ResetWithCode_Match()
    {
        _session.GetAccountCode().Returns("1234");
        var r = Create().ResetPasswordWithCode("1234", "e");
        Assert.Equal((int)ReturnData.ReturnCode.OK, r.errorCode);
        _session.Received().SetAccountToken(Arg.Is<string>(t => t.Length > 0));
    }

    private void SessionReady(uint id = 5, string token = "tok")
    {
        _session.GetAccountId().Returns(id);
        _session.GetAccountToken().Returns(token);
    }

    [Fact]
    public void ResetWithToken_EmptyInput()
    {
        var p = Create();
        Assert.Equal((int)ReturnData.ReturnCode.UserDoesNotExist, p.ResetPasswordWithToken("", Enc(GoodPassword)).errorCode);
        Assert.Equal((int)ReturnData.ReturnCode.UserDoesNotExist, p.ResetPasswordWithToken("tok", null!).errorCode);
    }

    [Fact]
    public void ResetWithToken_NoAccountInSession()
    {
        SessionReady(0);
        Assert.Equal((int)ReturnData.ReturnCode.SessionTimedOut, Create().ResetPasswordWithToken("tok", Enc(GoodPassword)).errorCode);
    }

    [Fact]
    public void ResetWithToken_TokenMismatch()
    {
        SessionReady(5, "other");
        Assert.Equal((int)ReturnData.ReturnCode.SessionTimedOut, Create().ResetPasswordWithToken("tok", Enc(GoodPassword)).errorCode);
    }

    [Fact]
    public void ResetWithToken_InvalidPassword()
    {
        SessionReady();
        Assert.Equal((int)ReturnData.ReturnCode.UserDoesNotExist, Create().ResetPasswordWithToken("tok", Enc("short")).errorCode);
    }

    [Fact]
    public void ResetWithToken_AccountNotFound()
    {
        SessionReady();
        Assert.Equal((int)ReturnData.ReturnCode.SessionTimedOut, Create().ResetPasswordWithToken("tok", Enc(GoodPassword)).errorCode);
    }

    [Fact]
    public void ResetWithToken_Success()
    {
        SessionReady();
        var acc = Account();
        _repo.GetAccountWithId(5).Returns(acc);
        var r = Create().ResetPasswordWithToken("tok", Enc("NewPassw0rd"));
        Assert.Equal((int)ReturnData.ReturnCode.OK, r.errorCode);
        _repo.Received().SetNewPassword(5, Hash("NewPassw0rd", Salt));
        _repo.Received().ClearFlag(5, (uint)UserFlags.MustChangePassword);
        _repo.Received().DeleteTokens(5);
    }

    [Fact]
    public void ResetWithToken_ClearFlagThrows_RestoresPassword()
    {
        SessionReady();
        var acc = Account();
        _repo.GetAccountWithId(5).Returns(acc);
        _repo.When(x => x.ClearFlag(5, Arg.Any<uint>())).Throw(new InvalidOperationException("boom"));
        var r = Create().ResetPasswordWithToken("tok", Enc("NewPassw0rd"));
        Assert.Equal((int)ReturnData.ReturnCode.ErrorInData, r.errorCode);
        _repo.Received().SetNewPassword(5, acc.password);
        _repo.DidNotReceive().DeleteTokens(Arg.Any<uint>());
    }

    // ---- admin ----

    [Fact]
    public void IsAdminClient_Configured()
    {
        var p = Create();
        Assert.True(p.IsAdminClient(new[] { "x", "Admin1" }));
        Assert.False(p.IsAdminClient(new[] { "AccountWeb" }));
        Assert.False(p.IsAdminClient(Array.Empty<string>()));
    }

    [Fact]
    public void IsAdminClient_DefaultFallback()
    {
        var p = Create(new AccountConfig());
        Assert.True(p.IsAdminClient(new[] { "AccountWeb" }));
        Assert.False(p.IsAdminClient(new[] { "other" }));
    }

    [Fact]
    public void AdminSearchUsers_InvalidFlags() =>
        Assert.Equal(AccountData.ErrorCode.ErrorInData, Create().AdminSearchUsers("q", 1024).errorCode);

    [Fact]
    public void AdminSearchUsers_Success_NullQueryBecomesEmpty()
    {
        var list = new List<AdminUserData> { new() { id = 1 } };
        _repo.SearchAccounts("", 1, 50).Returns(list);
        var r = Create().AdminSearchUsers(null!, 1);
        Assert.Same(list, r.users);
    }

    [Fact]
    public void AdminGetUser_FoundAndNotFound()
    {
        var u = new AdminUserData { id = 3 };
        _repo.GetAdminAccount(3).Returns(u);
        var p = Create();
        Assert.Same(u, p.AdminGetUser(3));
        Assert.Equal(AccountData.ErrorCode.UserDoesNotExist, p.AdminGetUser(4).errorCode);
    }

    private static AdminUserData Existing() => new() { id = 3, username = "user", nickname = "nick", flags = 1 };

    [Fact]
    public void AdminUpdateUser_Null() =>
        Assert.Equal(AccountData.ErrorCode.ErrorInData, Create().AdminUpdateUser(null!).errorCode);

    [Fact]
    public void AdminUpdateUser_NotFound() =>
        Assert.Equal(AccountData.ErrorCode.UserDoesNotExist, Create().AdminUpdateUser(new AdminUpdateUserData { id = 3 }).errorCode);

    [Fact]
    public void AdminUpdateUser_NicknameInvalid()
    {
        _repo.GetAdminAccount(3).Returns(Existing());
        var r = Create().AdminUpdateUser(new AdminUpdateUserData { id = 3, nickname = "bad nick!" });
        Assert.Equal(AccountData.ErrorCode.NicknameInvalidCharacters, r.errorCode);
    }

    [Fact]
    public void AdminUpdateUser_NicknameEqualsUsername()
    {
        _repo.GetAdminAccount(3).Returns(Existing());
        var r = Create().AdminUpdateUser(new AdminUpdateUserData { id = 3, nickname = "user" });
        Assert.Equal(AccountData.ErrorCode.NicknameAndUsernameEqual, r.errorCode);
    }

    [Fact]
    public void AdminUpdateUser_InvalidFlags()
    {
        _repo.GetAdminAccount(3).Returns(Existing());
        var r = Create().AdminUpdateUser(new AdminUpdateUserData { id = 3, nickname = "nick", flags = 1024 });
        Assert.Equal(AccountData.ErrorCode.ErrorInData, r.errorCode);
    }

    [Fact]
    public void AdminUpdateUser_NicknameUnchanged_NullFlagsKeepsFlags()
    {
        _repo.GetAdminAccount(3).Returns(Existing());
        var r = Create().AdminUpdateUser(new AdminUpdateUserData { id = 3, nickname = "nick", email = null! });
        Assert.Equal(3u, r.id);
        _repo.Received().UpdateAccount(3, "nick", "", 1);
    }

    [Fact]
    public void AdminUpdateUser_Success_NewNickname()
    {
        _repo.GetAdminAccount(3).Returns(Existing());
        Create().AdminUpdateUser(new AdminUpdateUserData { id = 3, nickname = " newnick ", email = " e@x.y ", flags = 4 });
        _repo.Received().UpdateAccount(3, "newnick", "e@x.y", 4);
    }

    [Fact]
    public void AdminSetPassword_NullOrEmpty()
    {
        var p = Create();
        Assert.Equal(AccountData.ErrorCode.ErrorInData, p.AdminSetPassword(null!).errorCode);
        Assert.Equal(AccountData.ErrorCode.ErrorInData, p.AdminSetPassword(new AdminSetPasswordData { id = 3, password = "" }).errorCode);
    }

    [Fact]
    public void AdminSetPassword_NotFound() =>
        Assert.Equal(AccountData.ErrorCode.UserDoesNotExist,
            Create().AdminSetPassword(new AdminSetPasswordData { id = 3, password = Enc(GoodPassword) }).errorCode);

    [Fact]
    public void AdminSetPassword_InvalidPassword()
    {
        _repo.GetAdminAccount(3).Returns(Existing());
        Assert.Equal(AccountData.ErrorCode.PasswordInvalidLength,
            Create().AdminSetPassword(new AdminSetPasswordData { id = 3, password = Enc("short") }).errorCode);
    }

    [Fact]
    public void AdminSetPassword_Success()
    {
        var u = Existing();
        _repo.GetAdminAccount(3).Returns(u);
        var r = Create().AdminSetPassword(new AdminSetPasswordData { id = 3, password = Enc(GoodPassword) });
        Assert.Same(u, r);
        _repo.Received().SetPasswordAndSalt(3, Arg.Any<string>(), Arg.Is<byte[]>(s => s.Length == 16));
        _repo.Received().DeleteTokens(3);
    }
}
