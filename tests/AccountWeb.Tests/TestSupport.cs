using AccountWeb.Providers;
using DFCommonLib.Config;
using DFCommonLib.Utils;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccountWeb.Tests;

/// <summary>Initializes DFLogger once for all tests (as Program.cs does).</summary>
public sealed class LoggerFixture
{
    public LoggerFixture()
    {
        new DFServices(new ServiceCollection()).SetupLogger();
    }
}

[CollectionDefinition(LoggerCollection.Name)]
public sealed class LoggerCollection : ICollectionFixture<LoggerFixture>
{
    public const string Name = "Logger";
}

internal static class TestSettings
{
    public static IConfigurationHelper Helper(object? settings)
    {
        var helper = Substitute.For<IConfigurationHelper>();
        helper.Settings.Returns(settings as AppSettings);
        return helper;
    }

    public static AccountWebSettings Configured(params string[] admins) => new()
    {
        AccountServer = new AccountServerSettings
        {
            Endpoint = "http://accountserver:8080",
            ClientId = "AccountWeb",
            ClientSecret = "secret",
            Scope = "scope",
        },
        AdminUsers = [.. admins],
    };
}
