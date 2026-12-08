using AccountCommon.SharedModel;
using AccountWeb.Providers;
using DFCommonLib.Logger;

namespace AccountWeb.Controllers;

public sealed record CreateUserRequest(string? Username, string? Password, string? Nickname, string? Email);

/// <summary>Creates new DarkFactor accounts. Requires a signed-in AccountWeb user.</summary>
public static class AccountEndpoints
{
    public const int MaxFieldLength = 100;
    public const string NotAllowedMessage = "This account is not allowed to use AccountWeb.";

    public static void Map(WebApplication app)
    {
        app.MapPost("/api/accounts", CreateAsync).RequireAuthorization();
        app.MapGet("/api/accounts", SearchAsync).RequireAuthorization();
        app.MapGet("/api/accounts/{id}", GetAsync).RequireAuthorization();
        app.MapPut("/api/accounts/{id}", UpdateAsync).RequireAuthorization();
        app.MapPut("/api/accounts/{id}/password", SetPasswordAsync).RequireAuthorization();
    }

    // What the browser gets for an account. Password and salt never leave the AccountServer.
    internal static object ToDto(AdminUserData user) => new
    {
        id = user.id,
        username = user.username,
        nickname = user.nickname,
        email = user.email,
        flags = user.flags,
        loginType = user.logintype switch { 1 => "DarkFactor", 2 => "GameCenter", _ => "Unknown" },
        created = user.created,
        lastLogin = user.lastlogin,
        numLogins = user.numlogins,
    };

    internal static async Task<IResult> SearchAsync(
        string? query, uint? flags, IAccountService accounts, CancellationToken cancellationToken)
    {
        if ((query?.Length ?? 0) > MaxFieldLength)
        {
            return Results.BadRequest(new { error = $"Search can be at most {MaxFieldLength} characters." });
        }

        if (((flags ?? 0) & ~(uint)UserFlags.All) != 0)
        {
            return Results.BadRequest(new { error = "Unknown user flag." });
        }

        var result = await accounts.SearchUsersAsync(query?.Trim(), flags ?? 0, cancellationToken);
        return result.Status == AccountResultStatus.Ok
            ? Results.Ok((result.Users ?? []).Select(ToDto))
            : ErrorResult(result);
    }

    internal static async Task<IResult> GetAsync(uint id, IAccountService accounts, CancellationToken cancellationToken)
    {
        var result = await accounts.GetUserAsync(id, cancellationToken);
        return result.Status == AccountResultStatus.Ok ? Results.Ok(ToDto(result.User!)) : ErrorResult(result);
    }

    // Flags is the users.flags bitmask (see UserFlags). Left out, the flags are not changed.
    public sealed record UpdateUserRequest(string? Nickname, string? Email, uint? Flags);

    internal static async Task<IResult> UpdateAsync(
        uint id, UpdateUserRequest? request, IAccountService accounts, HttpContext http, CancellationToken cancellationToken)
    {
        var nickname = request?.Nickname?.Trim();
        var email = request?.Email?.Trim();
        if (string.IsNullOrEmpty(nickname))
        {
            return Results.BadRequest(new { error = "Nickname is required." });
        }

        if (nickname.Length > MaxFieldLength || (email?.Length ?? 0) > MaxFieldLength)
        {
            return Results.BadRequest(new { error = $"Fields can be at most {MaxFieldLength} characters." });
        }

        if (request!.Flags is uint flags && (flags & ~(uint)UserFlags.All) != 0)
        {
            return Results.BadRequest(new { error = "Unknown user flag." });
        }

        var result = await accounts.UpdateUserAsync(id, nickname, email, request.Flags, cancellationToken);
        if (result.Status != AccountResultStatus.Ok)
        {
            return ErrorResult(result);
        }

        DFLogger.LogOutput(
            DFLogLevel.INFO,
            "UpdateAccount",
            $"Account {id} updated by '{http.User.Identity?.Name}' (flags: {(UserFlags)result.User!.flags}).");
        return Results.Ok(ToDto(result.User!));
    }

    public sealed record SetPasswordRequest(string? Password);

    internal static async Task<IResult> SetPasswordAsync(
        uint id, SetPasswordRequest? request, IAccountService accounts, HttpContext http, CancellationToken cancellationToken)
    {
        var password = request?.Password;
        if (string.IsNullOrEmpty(password) || password.Length > MaxFieldLength)
        {
            return Results.BadRequest(new { error = "Password is required." });
        }

        var result = await accounts.SetPasswordAsync(id, password, cancellationToken);
        if (result.Status != AccountResultStatus.Ok)
        {
            return ErrorResult(result);
        }

        DFLogger.LogOutput(DFLogLevel.INFO, "SetPassword", $"Password for account {id} set by '{http.User.Identity?.Name}'.");
        return Results.NoContent();
    }

    internal static async Task<IResult> CreateAsync(
        CreateUserRequest? request, IAccountService accounts, HttpContext http, CancellationToken cancellationToken) =>
        (await CreateCoreAsync(request, accounts, $"'{http.User.Identity?.Name}'", cancellationToken)).Result;

    /// <summary>
    /// Validates the request and creates the account. <paramref name="createdBy"/> is only used for the
    /// log line. Returns the HTTP result and, if an account was created, the account server's answer.
    /// </summary>
    internal static async Task<(IResult Result, AccountResult? Created)> CreateCoreAsync(
        CreateUserRequest? request, IAccountService accounts, string createdBy, CancellationToken cancellationToken)
    {
        var username = request?.Username?.Trim();
        var nickname = request?.Nickname?.Trim();
        var email = request?.Email?.Trim();
        var password = request?.Password;
        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(nickname) || string.IsNullOrEmpty(password))
        {
            return (Results.BadRequest(new { error = "Username, nickname and password are required." }), null);
        }

        if (username.Length > MaxFieldLength || nickname.Length > MaxFieldLength ||
            password.Length > MaxFieldLength || (email?.Length ?? 0) > MaxFieldLength)
        {
            return (Results.BadRequest(new { error = $"Fields can be at most {MaxFieldLength} characters." }), null);
        }

        var result = await accounts.CreateAccountAsync(username, password, nickname, email, cancellationToken);
        if (result.Status != AccountResultStatus.Ok)
        {
            return (ErrorResult(result), null);
        }

        DFLogger.LogOutput(
            DFLogLevel.INFO,
            "CreateAccount",
            $"Account {result.AccountId} '{username}' created by {createdBy}.");
        return (Results.Created(
            $"/api/accounts/{result.AccountId}",
            new { id = result.AccountId, username, nickname = result.Nickname }), result);
    }

    internal static IResult ErrorResult(AccountResult result) => result.Status switch
    {
        AccountResultStatus.InvalidCredentials => Results.Json(
            new { error = result.Error ?? "Invalid username or password." }, statusCode: StatusCodes.Status401Unauthorized),
        AccountResultStatus.InvalidInput => Results.BadRequest(new { error = result.Error ?? "Invalid input." }),
        AccountResultStatus.AlreadyExists => Results.Conflict(new { error = result.Error ?? "User already exists." }),
        AccountResultStatus.Forbidden => Results.Json(
            new { error = result.Error ?? NotAllowedMessage }, statusCode: StatusCodes.Status403Forbidden),
        AccountResultStatus.NotFound => Results.NotFound(new { error = result.Error ?? "User does not exist." }),
        AccountResultStatus.NotAllowed => Results.Json(
            new { error = "The account server does not allow AccountWeb to manage users. Add its client id to AdminClients in the AccountServer config." },
            statusCode: StatusCodes.Status502BadGateway),
        AccountResultStatus.NotConfigured => Results.Json(
            new { error = "The account server is not configured." }, statusCode: StatusCodes.Status503ServiceUnavailable),
        _ => Results.Json(new { error = "Unable to reach the account server." }, statusCode: StatusCodes.Status502BadGateway),
    };
}
