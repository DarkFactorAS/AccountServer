using System.Net;
using System.Net.Http.Json;
using AccountWeb.Controllers;
using AccountWeb.Providers;
using DFCommonLib.Config;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccountWeb.Tests;

/// <summary>In-process AccountWeb with a substitute IAccountService; never contacts an AccountServer.</summary>
internal sealed class EndpointHost : IAsyncDisposable
{
    public IAccountService Accounts { get; } = Substitute.For<IAccountService>();
    public SetupState State { get; } = new();
    public AccountWebSettings Settings { get; }
    public WebApplication App { get; }
    public HttpClient Client { get; }

    public EndpointHost(AccountWebSettings settings)
    {
        Settings = settings;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAccountWebAuthentication();
        builder.Services.AddSingleton(Accounts);
        builder.Services.AddSingleton(TestSettings.Helper(settings));
        builder.Services.AddSingleton(State);
        App = builder.Build();
        App.UseAuthentication();
        App.UseAuthorization();
        AuthEndpoints.Map(App);
        AccountEndpoints.Map(App);
        SetupEndpoints.Map(App);
        App.StartAsync().GetAwaiter().GetResult();
        Client = App.GetTestClient();
    }

    /// <summary>Signs in as <paramref name="username"/> (must be an admin) and keeps the cookie.</summary>
    public async Task<HttpClient> LoginAsync(string username = "alice")
    {
        Accounts.LoginAsync(username, "pw", Arg.Any<CancellationToken>())
            .Returns(new AccountResult(AccountResultStatus.Ok, "Alice", 1));
        var response = await Client.PostAsJsonAsync("/api/auth/login", new { username, password = "pw" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(WebAuthentication.CookieName));
        var authed = App.GetTestClient();
        authed.DefaultRequestHeaders.Add("Cookie", cookie.Split(';')[0]);
        return authed;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.DisposeAsync();
    }
}
