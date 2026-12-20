using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace AccountClient.Tests;

public record RecordedRequest(string Method, string Path, string? Authorization, string Body);

/// <summary>Loopback fake of the AccountServer: OAuth2 token endpoints and Account/&lt;Method&gt; PUT endpoints.</summary>
public class FakeAccountServer : IAsyncLifetime
{
    public const string AccessToken = "fake-access-token";
    private WebApplication? _app;

    public string Url { get; private set; } = "";
    public ConcurrentQueue<RecordedRequest> Requests { get; } = new();

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        _app = builder.Build();
        _app.Run(Handle);
        await _app.StartAsync();
        Url = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
    }

    public async Task DisposeAsync()
    {
        if (_app != null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    private async Task Handle(HttpContext context)
    {
        var body = await new StreamReader(context.Request.Body).ReadToEndAsync();
        var path = context.Request.Path.Value ?? "";
        Requests.Enqueue(new RecordedRequest(context.Request.Method, path, context.Request.Headers.Authorization.ToString(), body));

        object response;
        if (path == "/Account/Auth")
        {
            var state = JsonDocument.Parse(body).RootElement.GetProperty("State").GetString();
            response = new { errorCode = 0, Code = "fake-code", State = state };
        }
        else if (path == "/Account/Code")
        {
            var state = JsonDocument.Parse(body).RootElement.GetProperty("State").GetString();
            response = new { errorCode = 0, AccessToken, ExpiresIn = 3600, State = state };
        }
        else
        {
            response = new { fake = path.Substring("/Account/".Length) };
        }
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(response));
    }
}
