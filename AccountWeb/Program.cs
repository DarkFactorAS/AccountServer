using AccountWeb.Controllers;
using AccountWeb.Providers;
using DFCommonLib.Config;
using DFCommonLib.Logger;
using DFCommonLib.Utils;

const string Html = "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>DarkFactor - Accounts</title></head><body><h1 style=\"text-align:center\">DarkFactor - Accounts</h1><p style=\"text-align:center\">Frontend not built. Run <code>npm run build</code> in AccountWeb.</p></body></html>";

Directory.SetCurrentDirectory(AppContext.BaseDirectory);
var builder = WebApplication.CreateBuilder(args);

// Config/appsettings.<env>.json is copied next to the binaries (from config/AccountWeb). Adding it after the
// defaults keeps framework keys (Logging, ...) in the file, while environment variables and command-line args
// are added again last so they still override it.
var environmentName = builder.Environment.EnvironmentName;
// AddJsonFile resolves relative to the content root (AppContext.BaseDirectory, set as current directory above).
var relativeConfigFile = Path.Combine("Config", $"appsettings.{environmentName}.json");
var configFile = Path.Combine(AppContext.BaseDirectory, relativeConfigFile);
builder.Configuration
    .AddJsonFile(relativeConfigFile, optional: true, reloadOnChange: false)
    .AddEnvironmentVariables()
    .AddCommandLine(args);

builder.Services.AddAccountWebAuthentication();
builder.Services.AddSingleton<IConfigurationHelper, ConfigurationHelper<AccountWebSettings>>();
builder.Services.AddAccountServerClient();
builder.Services.AddSingleton<SetupState>();
new DFServices(builder.Services)
    .SetupLogger()
    .LogToConsole(DFLogLevel.INFO);

DFLogger.LogOutput(DFLogLevel.INFO, "Startup", $"Loading configuration for environment '{environmentName}': Config/appsettings.{environmentName}.json");
if (!File.Exists(configFile))
{
    DFLogger.LogOutput(DFLogLevel.WARNING, "Startup", $"Config file not found: {configFile}. Copy the matching template from config/AccountWeb and fill it in.");
}
// ConfigurationHelper resolves Config/ from the current directory and fails when that folder is missing, which is
// the case when no config file was copied at build time. The application directory may not be writable (the Docker
// image runs as the non-root 'app' user), so fall back to an empty Config folder under the temp directory instead.
var configDirectory = Path.GetDirectoryName(configFile)!;
if (!Directory.Exists(configDirectory))
{
    try
    {
        Directory.CreateDirectory(configDirectory);
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
    {
        var fallbackRoot = Path.Combine(Path.GetTempPath(), "AccountWeb");
        Directory.CreateDirectory(Path.Combine(fallbackRoot, "Config"));
        // The content root was already captured by the builder, so this only affects ConfigurationHelper's lookup.
        Directory.SetCurrentDirectory(fallbackRoot);
        DFLogger.LogOutput(DFLogLevel.WARNING, "Startup", $"Cannot create {configDirectory} ({ex.Message}); using empty config folder {Path.Combine(fallbackRoot, "Config")}.");
    }
}

var app = builder.Build();
// Static files (the SPA shell and its assets) are public; they hold no data. They must run
// before authorization, or the fallback policy would block them for logged-out users.
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

var settings = app.Services.GetRequiredService<IConfigurationHelper>().Settings as AccountWebSettings;
// No database: the AccountServer endpoint is the connection that matters. Secrets (ClientSecret) are never logged.
DFLogger.LogOutput(DFLogLevel.INFO, "Startup", $"AccountServer endpoint: {settings?.AccountServer?.Endpoint ?? "(not set)"}");
StartupReport.Log(settings, environmentName);

app.MapGet("/api/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
AuthEndpoints.Map(app);
AccountEndpoints.Map(app);
SetupEndpoints.Map(app);

// SPA fallback (public: the app shows its login page); unknown /api routes stay 404.
app.MapFallback(context =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return Task.CompletedTask;
    }

    context.Response.ContentType = "text/html";
    var index = app.Environment.WebRootFileProvider.GetFileInfo("index.html");
    return index.Exists ? context.Response.SendFileAsync(index) : context.Response.WriteAsync(Html);
}).AllowAnonymous();

app.Run();
