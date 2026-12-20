# AccountWeb

Small web front end for the AccountServer. Sign in with an admin DarkFactor account,
then create new users (username, nickname, password and optional email).

Users are created through the AccountServer's `CreateAccount` API with the AccountClient, so
they get the same validation, salting and hashing as accounts created anywhere else. AccountWeb
has no database connection of its own.

Layout and stack follow the DarkAIFactory dashboard: ASP.NET Core minimal API + React,
Tailwind and Vite, cookie session, light/dark theme.

## Configuration

Copy `Config/appsettings.Template.json` to `Config/appsettings.<Environment>.json` and fill in the
AccountServer endpoint and the OAuth2 client credentials AccountWeb uses to call it.

### Admin users

To sign in, an account must be listed in `AdminUsers` **and** have the `Admin` flag in the
account database (users.flags bit 1). AccountWeb signs in through the AccountServer's
`LoginAdmin` API, which also refuses accounts with the `Blocked` flag or the `MustChangePassword`
flag (users.flags bit 8). A `MustChangePassword` account has to reset its password through the
reset-password flow first, which clears the flag.

```json
"AdminUsers": [ "alice", "bob" ]
```

- Names are login usernames (not nicknames), compared case-insensitively.
- The list is checked at sign-in and on every request, so removing a name locks that user
  out on their next request. Config changes need a restart.
- An empty list means nobody can sign in (login answers 503 "No admin users are configured").
- A valid account that is not on the list, or lacks the `Admin` flag, gets 403 "This account is
  not allowed to use AccountWeb". The flag is checked at sign-in only; removing it takes effect
  at the next sign-in.
- Set the flag on the user's edit panel in AccountWeb, or directly:
  `UPDATE users SET flags = flags | 1 WHERE username = 'alice';`

### First-run setup (creating the first admin)

While `AdminUsers` is empty, AccountWeb shows a **Create the first account** page instead of the
login page:

1. Open AccountWeb **from the machine it runs on** (`http://localhost:...`) and create the account.
   It gets the `Admin` flag automatically.
2. Add the username to `AdminUsers` in `Config/appsettings.<Environment>.json` (the page shows the exact file).
3. Restart AccountWeb and sign in.

Safeguards: setup is only offered to loopback requests, only while `AdminUsers` is empty, and
only for **one** account per process start (later requests get 403 until restart).

In Docker, browser requests arrive from the Docker gateway, not loopback. Set
`"AllowRemoteSetup": true` for the first run, then set it back to `false` together with adding
the admin name. Never leave it on for a server reachable from outside.

| Method | Path                       | Auth | Purpose |
|--------|----------------------------|------|---------|
| GET    | `/api/setup/status`        | none | `{ setupMode, configFile? }` |
| POST   | `/api/setup/first-account` | none (setup only) | Create the first account |

## Run locally

```sh
# Backend (http://localhost:5000)
dotnet run --project AccountWeb/AccountWeb.csproj --environment Development --urls http://localhost:5000

# Frontend dev server with API proxy (http://localhost:5174)
cd AccountWeb
npm install
npm run dev
```

`npm run build` writes the frontend to `dist/`; the Docker image serves it from `wwwroot/`.

## API

| Method | Path               | Auth   | Purpose                        |
|--------|--------------------|--------|--------------------------------|
| GET    | `/api/health`      | none   | Health check                   |
| POST   | `/api/auth/login`  | none   | Sign in `{username, password}` |
| POST   | `/api/auth/logout` | none   | Sign out                       |
| GET    | `/api/auth/me`     | cookie | Current user                   |
| POST   | `/api/accounts`    | cookie | Create user `{username, password, nickname, email?}` |
| GET    | `/api/accounts?query=&flags=` | cookie | Search users (username/nickname/email, newest 50); `flags` = only users with all those bits |
| GET    | `/api/accounts/{id}`   | cookie | One user |
| PUT    | `/api/accounts/{id}`   | cookie | Edit `{nickname, email, flags?}` |
| PUT    | `/api/accounts/{id}/password` | cookie | Set a new password `{password}`; signs out saved logins |

### Editing users and passwords

The Users panel searches accounts and lets an admin change nickname and email, or set a new
password. Username and login type cannot be changed. Setting a password gives the account a fresh
salt and deletes its saved login tokens, so devices that stayed logged in must sign in again.

These use the AccountServer's `Admin*` endpoints, which only accept OAuth2 clients listed in the
AccountServer's `AdminClients` setting (default `["AccountWeb"]`). If AccountWeb uses another
client id, add it there, or editing fails with "The account server does not allow AccountWeb to
manage users".

## Docker

```sh
docker build -f AccountWeb/Dockerfile --secret id=nuget_username,env=NUGET_USERNAME --secret id=nuget_token,env=NUGET_TOKEN .
```

or `docker compose up accountweb` from the repository root (port 5101).

## Testing and coverage

Run the .NET tests (AccountCommon, AccountClient, AccountServer and AccountWeb) from the repository root:

```sh
dotnet test AccountServer.sln
```

Run the React tests (Vitest) in `AccountWeb`:

```sh
cd AccountWeb
npm run test
```

Run everything with coverage:

```sh
./coverage.sh
```

The script runs the .NET and React tests with coverage and merges them with ReportGenerator. The
HTML report is written to `coverage/index.html` and the text summary to `coverage/Summary.txt`,
with one line per module and a combined total.

Excluded from coverage (see `coverlet.runsettings`): AccountTestClient, `Program.cs`, `Startup.cs`,
plain DTOs (argument data, login/create-account models, `UserFlags`, AccountServer models),
`AccountRepository`, `AccountDatabasePatcher`, the AccountServer `StartupReport` and
`AccountWebSettings` (`AccountWeb/Providers/AccountWebSettings.cs`).

CI publishes the coverage summary on each run. It does not enforce a coverage threshold.
