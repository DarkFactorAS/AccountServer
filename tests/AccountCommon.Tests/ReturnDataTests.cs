using AccountCommon.SharedModel;

namespace AccountCommon.Tests;

public class ReturnDataTests
{
    [Fact]
    public void OKMessage_ReturnsCodeZero()
    {
        var result = ReturnData.OKMessage();
        Assert.Equal(0, result.errorCode);
    }
}
