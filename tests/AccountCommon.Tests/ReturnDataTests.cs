using AccountCommon.SharedModel;
using DFCommonLib.HttpApi;
using Newtonsoft.Json;

namespace AccountCommon.Tests;

public class ReturnDataTests
{
    [Fact]
    public void OKMessage_Default_ReturnsCodeZeroAndOK()
    {
        var result = ReturnData.OKMessage();
        Assert.Equal(0, result.errorCode);
        Assert.Equal("OK", result.message);
    }

    [Fact]
    public void OKMessage_Custom_ReturnsCustomMessage()
    {
        var result = ReturnData.OKMessage("Custom");
        Assert.Equal(0, result.errorCode);
        Assert.Equal("Custom", result.message);
    }

    [Fact]
    public void ConvertFromReturnData_ZeroCodeWithValidJson_ReturnsDeserialized()
    {
        var inner = new ReturnData(ReturnData.ReturnCode.NotValidEmail, "inner");
        var api = new WebAPIData(0, JsonConvert.SerializeObject(inner));

        var result = ReturnData.ConvertFromReturnData(api);

        Assert.Equal((int)ReturnData.ReturnCode.NotValidEmail, result.errorCode);
        Assert.Equal("inner", result.message);
    }

    [Fact]
    public void ConvertFromReturnData_ZeroCodeWithNullJson_ReturnsErrorInData()
    {
        var api = new WebAPIData(0, "null");

        var result = ReturnData.ConvertFromReturnData(api);

        Assert.Equal((int)ReturnData.ReturnCode.ErrorInData, result.errorCode);
        Assert.Equal("null", result.message);
    }

    [Fact]
    public void ConvertFromReturnData_NonZeroCode_MapsCodeAndMessage()
    {
        var api = new WebAPIData((int)ReturnData.ReturnCode.WrongPassword, "bad");

        var result = ReturnData.ConvertFromReturnData(api);

        Assert.Equal((int)ReturnData.ReturnCode.WrongPassword, result.errorCode);
        Assert.Equal("bad", result.message);
    }

    [Fact]
    public void ErrorMessage_WithMessage_UsesGivenMessage()
    {
        var result = ReturnData.ErrorMessage(ReturnData.ReturnCode.UserAlreadyExist, "msg");
        Assert.Equal((int)ReturnData.ReturnCode.UserAlreadyExist, result.errorCode);
        Assert.Equal("msg", result.message);
    }

    [Fact]
    public void ErrorMessage_WithoutMessage_UsesDefaultMessage()
    {
        var result = ReturnData.ErrorMessage(ReturnData.ReturnCode.NotValidEmail);
        Assert.Equal((int)ReturnData.ReturnCode.NotValidEmail, result.errorCode);
        Assert.Equal("Not a valid email", result.message);
    }

    [Theory]
    [InlineData(ReturnData.ReturnCode.UserDoesNotExist, "User does not exist")]
    [InlineData(ReturnData.ReturnCode.UserAlreadyExist, "User already exist")]
    [InlineData(ReturnData.ReturnCode.ErrorInData, "Error in the data")]
    [InlineData(ReturnData.ReturnCode.TokenLoginError, "Token login error")]
    [InlineData(ReturnData.ReturnCode.WrongPassword, "Wrong password")]
    // Existing behaviour: InvalidUsername reuses the "Wrong password" text.
    [InlineData(ReturnData.ReturnCode.InvalidUsername, "Wrong password")]
    // Existing typos are asserted as-is.
    [InlineData(ReturnData.ReturnCode.UsernameInvalidCharacters, "Username contaisn valid characters")]
    [InlineData(ReturnData.ReturnCode.NicknameInvalidCharacters, "Nickname contains valid characters")]
    [InlineData(ReturnData.ReturnCode.PasswordInvalidCharacters, "Password contains invalid characters. User A-Z, 0-9")]
    [InlineData(ReturnData.ReturnCode.NicknameAlreadyExist, "Nickname already exist")]
    [InlineData(ReturnData.ReturnCode.NotValidEmail, "Not a valid email")]
    [InlineData(ReturnData.ReturnCode.SessionTimedOut, "Code verification timed out. Please try again")]
    [InlineData(ReturnData.ReturnCode.FailWithMailServer, "Could not send code")]
    [InlineData(ReturnData.ReturnCode.OK, "Unknown error code OK (0)")]
    [InlineData((ReturnData.ReturnCode)999, "Unknown error code  (999)")]
    public void GetMessageFromId_ReturnsExpectedMessage(ReturnData.ReturnCode code, string expected)
    {
        Assert.Equal(expected, ReturnData.GetMessageFromId(code));
    }

    [Fact]
    public void GetMessageFromId_OutOfRange_StartsWithUnknownErrorCode()
    {
        Assert.StartsWith("Unknown error code", ReturnData.GetMessageFromId((ReturnData.ReturnCode)999));
    }
}
