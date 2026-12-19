using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AccountCommon.SharedModel;
using AccountWeb.Controllers;
using AccountWeb.Providers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace AccountWeb.Tests;

[Collection(LoggerCollection.Name)]
public class SetupEndpointsTests
{
    private static HttpContext Remote(string? ip)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = ip is null ? null : IPAddress.Parse(ip);
        return http;
    }

    private static IWebHostEnvironment Env()
    {
        var env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns("Testing");
        return env;
    }

    [Theory]
    [InlineData("127.0.0.1", false, true)]
    [InlineData("::1", false, true)]
    [InlineData("10.0.0.5", false, false)]
    [InlineData("10.0.0.5", true, true)]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    public void IsSetupOpen_Remote(string? ip, bool allowRemote, bool expected)
    {
        var settings = TestSettings.Configured();
        settings.AllowRemoteSetup = allowRemote;
        Assert.Equal(expected, SetupEndpoints.IsSetupOpen(TestSettings.Helper(settings), new SetupState(), Remote(ip)));
    }

    [Fact]
    public void IsSetupOpen_ClosedWhenAdminsOrCreated()
    {
        var withAdmin = TestSettings.Helper(TestSettings.Configured("alice"));
        Assert.False(SetupEndpoints.IsSetupOpen(withAdmin, new SetupState(), Remote("127.0.0.1")));
        var created = new SetupState { CreatedUsername = "x" };
        Assert.False(SetupEndpoints.IsSetupOpen(TestSettings.Helper(TestSettings.Configured()), created, Remote("127.0.0.1")));
    }

    [Fact]
    public void IsSetupOpen_NonWebSettings_NotRemote()
    {
        var helper = TestSettings.Helper(new DFCommonLib.Config.AppSettings());
        Assert.False(SetupEndpoints.IsSetupOpen(helper, new SetupState(), Remote("10.1.1.1")));
        Assert.True(SetupEndpoints.IsSetupOpen(helper, new SetupState(), Remote("127.0.0.1")));
    }

    [Fact]
    public void Status_OpenAndClosed()
    {
        var open = (IValueHttpResult)SetupEndpoints.Status(
            TestSettings.Helper(TestSettings.Configured()), new SetupState(), Remote("127.0.0.1"), Env());
        Assert.Contains("setupMode = True", open.Value!.ToString());
        Assert.Contains("appsettings.Testing.json", open.Value!.ToString());
        var closed = (IValueHttpResult)SetupEndpoints.Status(
            TestSettings.Helper(TestSettings.Configured("a")), new SetupState(), Remote("127.0.0.1"), Env());
        Assert.Contains("setupMode = False", closed.Value!.ToString());
    }

    [Fact]
    public async Task Status_ViaHost_Anonymous()
    {
        // TestServer requests have no RemoteIpAddress, so the setup is only open with AllowRemoteSetup.
        var settings = TestSettings.Configured();
        settings.AllowRemoteSetup = true;
        await using var host = new EndpointHost(settings);
        var open = await host.Client.GetFromJsonAsync<JsonElement>("/api/setup/status");
        Assert.True(open.GetProperty("setupMode").GetBoolean());

        host.Settings.AdminUsers.Add("alice");
        var closed = await host.Client.GetFromJsonAsync<JsonElement>("/api/setup/status");
        Assert.False(closed.GetProperty("setupMode").GetBoolean());
    }

    private static CreateUserRequest Request() => new(" alice ", "pw", " Alice ", " a@x.y ");

    [Fact]
    public async Task FirstAccount_Success_SetsAdminFlag_AndClosesSetup()
    {
        var settings = TestSettings.Configured();
        settings.AllowRemoteSetup = true;
        await using var host = new EndpointHost(settings);
        host.Accounts.CreateAccountAsync("alice", "pw", "Alice", "a@x.y", Arg.Any<CancellationToken>())
            .Returns(new AccountResult(AccountResultStatus.Ok, "Alice", 4));
        host.Accounts.UpdateUserAsync(4, "Alice", "a@x.y", (uint)UserFlags.Admin, Arg.Any<CancellationToken>())
            .Returns(new AccountResult(AccountResultStatus.Ok, User: new AdminUserData { id = 4 }));

        var r = await host.Client.PostAsJsonAsync("/api/setup/first-account", Request());
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal("alice", host.State.CreatedUsername);

        var again = await host.Client.PostAsJsonAsync("/api/setup/first-account", Request());
        Assert.Equal(HttpStatusCode.Forbidden, again.StatusCode);
    }

    [Fact]
    public async Task FirstAccount_SetupClosed_403()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        var r = await host.Client.PostAsJsonAsync("/api/setup/first-account", Request());
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        await host.Accounts.DidNotReceiveWithAnyArgs().CreateAccountAsync(default!, default!, default!, default, default);
    }

    [Fact]
    public async Task FirstAccount_NonLoopbackDirectCall_403()
    {
        var accounts = Substitute.For<IAccountService>();
        var r = await SetupEndpoints.CreateFirstAccountAsync(
            Request(), accounts, TestSettings.Helper(TestSettings.Configured()), new SetupState(), Remote("8.8.8.8"), default);
        Assert.Equal(403, ((IStatusCodeHttpResult)r).StatusCode);
    }

    [Fact]
    public async Task FirstAccount_LoopbackDirectCall_Succeeds()
    {
        var accounts = Substitute.For<IAccountService>();
        accounts.CreateAccountAsync(default!, default!, default!, default, default)
            .ReturnsForAnyArgs(new AccountResult(AccountResultStatus.Ok, null, 4));
        accounts.UpdateUserAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(new AccountResult(AccountResultStatus.Ok));
        var state = new SetupState();
        var r = await SetupEndpoints.CreateFirstAccountAsync(
            Request(), accounts, TestSettings.Helper(TestSettings.Configured()), state, Remote("127.0.0.1"), default);
        Assert.Equal(201, ((IStatusCodeHttpResult)r).StatusCode);
        // Nickname falls back to the trimmed request nickname when the server returns none.
        await accounts.Received(1).UpdateUserAsync(4, "Alice", "a@x.y", (uint)UserFlags.Admin, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FirstAccount_CreateFails_KeepsSetupOpen()
    {
        var settings = TestSettings.Configured();
        settings.AllowRemoteSetup = true;
        await using var host = new EndpointHost(settings);
        host.Accounts.CreateAccountAsync(default!, default!, default!, default, default)
            .ReturnsForAnyArgs(new AccountResult(AccountResultStatus.AlreadyExists, Error: "dup"));
        var r = await host.Client.PostAsJsonAsync("/api/setup/first-account", Request());
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Null(host.State.CreatedUsername);
        await host.Accounts.DidNotReceiveWithAnyArgs().UpdateUserAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task FirstAccount_InvalidInput_400()
    {
        var settings = TestSettings.Configured();
        settings.AllowRemoteSetup = true;
        await using var host = new EndpointHost(settings);
        var r = await host.Client.PostAsJsonAsync("/api/setup/first-account", new { username = "" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Theory]
    [InlineData("flag failed")]
    [InlineData(null)]
    public async Task FirstAccount_FlagFails_502_ButSetupClosed(string? error)
    {
        var settings = TestSettings.Configured();
        settings.AllowRemoteSetup = true;
        await using var host = new EndpointHost(settings);
        host.Accounts.CreateAccountAsync(default!, default!, default!, default, default)
            .ReturnsForAnyArgs(new AccountResult(AccountResultStatus.Ok, "Alice", 4));
        host.Accounts.UpdateUserAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(new AccountResult(AccountResultStatus.NotAllowed, Error: error));
        var r = await host.Client.PostAsJsonAsync("/api/setup/first-account", Request());
        Assert.Equal(HttpStatusCode.BadGateway, r.StatusCode);
        Assert.Equal("alice", host.State.CreatedUsername);
    }
}
