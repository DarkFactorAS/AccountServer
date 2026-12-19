using AccountWeb.Providers;

namespace AccountWeb.Tests;

[Collection(LoggerCollection.Name)]
public class StartupReportTests
{
    public static TheoryData<AccountWebSettings?> Cases() => new()
    {
        null,
        new AccountWebSettings(),
        TestSettings.Configured("alice"),
        TestSettings.Configured(),
        new AccountWebSettings { AllowRemoteSetup = true, AdminUsers = [" "] },
        new AccountWebSettings { AllowRemoteSetup = true, AdminUsers = ["a"], AccountServer = new() { Endpoint = "http://localhost:5000", ClientId = "x" } },
        new AccountWebSettings { AccountServer = new() { Endpoint = "http://localhost:5000", ClientId = "x", ClientSecret = "s" } },
        new AccountWebSettings { AdminUsers = null! },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Log_DoesNotThrow(AccountWebSettings? settings)
    {
        var ex = Record.Exception(() => StartupReport.Log(settings, "Development"));
        Assert.Null(ex);
    }

    [Theory]
    [InlineData("true")]
    [InlineData(null)]
    public void Log_InContainerOrNot_DoesNotThrow(string? inContainer)
    {
        var old = Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER");
        try
        {
            Environment.SetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER", inContainer);
            foreach (var settings in Cases())
            {
                StartupReport.Log(settings, "Production");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER", old);
        }
    }
}
