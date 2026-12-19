using AccountCommon.SharedModel;

namespace AccountCommon.Tests;

public class AccountDataTests
{
    [Fact]
    public void DefaultConstructor_LeavesDefaults()
    {
        var data = new AccountData();
        Assert.Equal(0u, data.id);
        Assert.Null(data.nickname);
        Assert.Null(data.token);
        Assert.Null(data.flags);
    }

    [Fact]
    public void Constructor_SetsFields()
    {
        var data = new AccountData(7, "nick", "tok", 5);
        Assert.Equal(7u, data.id);
        Assert.Equal("nick", data.nickname);
        Assert.Equal("tok", data.token);
        Assert.Equal(5u, data.flags);
    }

    [Theory]
    [InlineData(AccountData.ErrorCode.OK, "Unknown error")]
    [InlineData(AccountData.ErrorCode.UserDoesNotExist, "User does not exist")]
    [InlineData(AccountData.ErrorCode.UserAlreadyExist, "User already exist")]
    [InlineData(AccountData.ErrorCode.ErrorInData, "Error in data")]
    [InlineData(AccountData.ErrorCode.TokenLoginError, "Token Loginerror")]
    [InlineData(AccountData.ErrorCode.WrongPassword, "Wrong username/password")]
    [InlineData(AccountData.ErrorCode.InvalidUsername, "Invalid Username")]
    [InlineData(AccountData.ErrorCode.UsernameInvalidCharacters, "Username has invalid characters")]
    [InlineData(AccountData.ErrorCode.NicknameInvalidCharacters, "Nickname has invalid characters")]
    [InlineData(AccountData.ErrorCode.PasswordInvalidLength, "Password length is invalid. Password must be between 8 and 20 characters long")]
    [InlineData(AccountData.ErrorCode.PasswordInvalidCharacters, "Password contains invalid characters. Valid characters are A-Z, 0-9, and special characters +$%*()")]
    [InlineData(AccountData.ErrorCode.NicknameAlreadyExist, "Nickname already exist")]
    [InlineData(AccountData.ErrorCode.NotValidEmail, "Not valid email")]
    [InlineData(AccountData.ErrorCode.NicknameAndUsernameEqual, "Nickname and username cannot be equal")]
    [InlineData(AccountData.ErrorCode.NotAuthorized, "This client is not allowed to manage accounts")]
    [InlineData(AccountData.ErrorCode.UserBlocked, "This account is blocked")]
    [InlineData(AccountData.ErrorCode.NotAdmin, "This account is not an admin")]
    [InlineData(AccountData.ErrorCode.MustChangePassword, "You must change your password before you can log in")]
    [InlineData((AccountData.ErrorCode)999, "Unknown error")]
    public void Error_SetsCodeAndMessage(AccountData.ErrorCode code, string expected)
    {
        var data = AccountData.Error(code);
        Assert.Equal(code, data.errorCode);
        Assert.False(string.IsNullOrEmpty(data.errorMessage));
        Assert.Equal(expected, data.errorMessage);
    }

    [Fact]
    public void AdminUserData_Error_SetsCodeAndMessage()
    {
        var data = AdminUserData.Error(AccountData.ErrorCode.NotAuthorized);
        Assert.Equal(AccountData.ErrorCode.NotAuthorized, data.errorCode);
        Assert.Equal("This client is not allowed to manage accounts", data.errorMessage);
    }

    [Fact]
    public void AdminUserListData_Error_SetsCodeAndMessage()
    {
        var data = AdminUserListData.Error(AccountData.ErrorCode.NotAdmin);
        Assert.Equal(AccountData.ErrorCode.NotAdmin, data.errorCode);
        Assert.Equal("This account is not an admin", data.errorMessage);
        Assert.Empty(data.users);
    }
}
