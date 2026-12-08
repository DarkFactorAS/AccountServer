using System.Net;
using AccountCommon.SharedModel;
using AccountWeb.Providers;
using DFCommonLib.Config;
using DFCommonLib.Logger;

namespace AccountWeb.Controllers;

/// <summary>
/// One-time state for first-run setup. After the first account is created, setup stays closed until
/// AccountWeb restarts (by then the new username should be in AdminUsers, which closes it for good).
/// </summary>
public sealed class SetupState
{
    public SemaphoreSlim Lock { get; } = new(1, 1);
    public string? CreatedUsername { get; set; }
}

/// <summary>
/// First-run setup: while AdminUsers is empty, lets someone on this machine (or anywhere, with
/// AllowRemoteSetup) create one account without signing in, to become the first admin.
/// </summary>
public static class SetupEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/setup/status", Status).AllowAnonymous();
        app.MapPost("/api/setup/first-account", CreateFirstAccountAsync).AllowAnonymous();
    }

    internal static bool IsSetupOpen(IConfigurationHelper configuration, SetupState state, HttpContext http)
    {
        if (AdminAccess.AdminUsers(configuration).Count > 0 || state.CreatedUsername is not null)
        {
            return false;
        }

        var allowRemote = (configuration.Settings as AccountWebSettings)?.AllowRemoteSetup ?? false;
        // No forwarded-headers middleware is used, so RemoteIpAddress is the real peer and cannot be spoofed by headers.
        var remote = http.Connection.RemoteIpAddress;
        return allowRemote || (remote is not null && IPAddress.IsLoopback(remote));
    }

    internal static IResult Status(
        IConfigurationHelper configuration, SetupState state, HttpContext http, IWebHostEnvironment environment)
    {
        if (IsSetupOpen(configuration, state, http))
        {
            return Results.Ok(new
            {
                setupMode = true,
                configFile = $"Config/appsettings.{environment.EnvironmentName}.json",
            });
        }

        return Results.Ok(new { setupMode = false });
    }

    internal static async Task<IResult> CreateFirstAccountAsync(
        CreateUserRequest? request,
        IAccountService accounts,
        IConfigurationHelper configuration,
        SetupState state,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        // Serialize so two simultaneous requests cannot both create a "first" account.
        await state.Lock.WaitAsync(cancellationToken);
        try
        {
            if (!IsSetupOpen(configuration, state, http))
            {
                return Results.Json(
                    new { error = "First-run setup is not available." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var (result, created) = await AccountEndpoints.CreateCoreAsync(
                request, accounts, $"first-run setup from {http.Connection.RemoteIpAddress}", cancellationToken);
            if (created is null)
            {
                return result;
            }

            // The account exists now: close setup even if setting the flag fails below.
            state.CreatedUsername = request!.Username!.Trim();

            // CreateAccount is a public API and cannot set flags, so give the first account the Admin
            // flag with an admin call. Without it the account could not sign in to AccountWeb.
            var flagged = await accounts.UpdateUserAsync(
                created.AccountId, created.Nickname ?? request.Nickname!.Trim(), request.Email?.Trim(),
                (uint)UserFlags.Admin, cancellationToken);
            if (flagged.Status != AccountResultStatus.Ok)
            {
                DFLogger.LogOutput(
                    DFLogLevel.ERROR,
                    "Setup",
                    $"First account '{state.CreatedUsername}' (account {created.AccountId}) was created, but setting the Admin flag failed: {flagged.Status} {flagged.Error}.");
                return Results.Json(
                    new { error = $"The account was created, but the Admin flag could not be set ({flagged.Error ?? flagged.Status.ToString()}). Set flags = 1 for account {created.AccountId} in the users table." },
                    statusCode: StatusCodes.Status502BadGateway);
            }

            DFLogger.LogOutput(
                DFLogLevel.WARNING,
                "Setup",
                $"First account '{state.CreatedUsername}' (account {created.AccountId}) created with the Admin flag. Add it to AdminUsers and restart AccountWeb.");
            return result;
        }
        finally
        {
            state.Lock.Release();
        }
    }
}
