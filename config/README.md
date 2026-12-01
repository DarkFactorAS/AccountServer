# Configuration

This folder holds the runtime configuration for the programs in this repository. Only the
`*.json.example` templates are committed; the real `appsettings.<Environment>.json` files are
created locally from them and are git-ignored.

```text
config/
├── AccountServer/      appsettings.{Production,Development,Acceptance}.json.example
├── AccountWeb/         appsettings.{Production,Development,Acceptance}.json.example
└── AccountTestClient/  appsettings.{Production,Development,Acceptance}.json.example
```

## 1. Which programs read this folder

| Program | Folder | Purpose |
|---------|--------|---------|
| AccountServer | `config/AccountServer/` | Account back end (OAuth2-protected API, MariaDB) |
| AccountWeb | `config/AccountWeb/` | Admin web front end that creates and edits users through AccountServer |
| AccountTestClient | `config/AccountTestClient/` | Test client that calls AccountServer through AccountClient |

Each program only reads its own subfolder. At build time the project copies
`config/<Project>/appsettings.*.json` (never the `*.example` templates) to `Config/` next to the
binaries (`bin/<Configuration>/<Framework>/Config/`), and the program reads
`Config/appsettings.<Environment>.json` from there. After editing a file in `config/<Project>/`,
build again (for example `dotnet run`) so the copy is updated.

Environment variables and command-line arguments override values from the file.

## 2. Environments and runtime files

Supported environments: `Production`, `Development` and `Acceptance`.

Create the runtime file by copying the template for your environment to the same folder without
`.example`, then fill in the empty values (database user/password, OAuth2 client id/secret, ...):

```sh
cp config/AccountServer/appsettings.Development.json.example config/AccountServer/appsettings.Development.json
cp config/AccountWeb/appsettings.Development.json.example config/AccountWeb/appsettings.Development.json
cp config/AccountTestClient/appsettings.Development.json.example config/AccountTestClient/appsettings.Development.json
```

Typical hosts per environment (as set in the templates):

| Environment | AccountServer DB host (`DatabaseConnection`) | AccountServer URL (AccountWeb / AccountTestClient) | Typical use |
|-------------|----------------------------------------------|-----------------------------------------------------|-------------|
| Production  | `accountdb:3306` (compose service name) | `http://accountserver:8080` | Everything in docker compose |
| Development | `localhost:5505` (DB port published by compose) | `http://localhost:5100` | Running with `dotnet run` on your machine |
| Acceptance  | `host.docker.internal:5505` | `http://host.docker.internal:5100` | Container that reaches services on the Docker host |

## 3. Keys each program reads

### AccountServer (`config/AccountServer/`)

| Key | Description |
|-----|-------------|
| `AppName` | Application name used in logs. |
| `EnableLogging` | Turns logging on or off. |
| `DatabaseConnection` | `Server`, `Port`, `Database`, `Username`, `Password`, `SSLMode` of the MariaDB account database. |
| `MailServer` | `ServerAddress`, `SenderName`, `SenderEmail`, `EmailSubject`, `EmailBody` for 2FA mails (`{0}` = code, `{1}` = user). |
| `LoginTokenHistoryExpirationDays` | Days a saved login token is kept (default `180`). |
| `AdminClients` | OAuth2 client ids allowed to call the `Admin*` endpoints (default `["AccountWeb"]`). |

### AccountWeb (`config/AccountWeb/`)

| Key | Description |
|-----|-------------|
| `AppName` | Application name used in logs. |
| `EnableLogging` | Turns logging on or off. |
| `AccountServer.Endpoint` | Base URL of the AccountServer. |
| `AccountServer.ClientId` | OAuth2 client id AccountWeb uses (must be listed in AccountServer's `AdminClients`). |
| `AccountServer.ClientSecret` | OAuth2 client secret. |
| `AccountServer.Scope` | OAuth2 scope, for example `read write`. |
| `AdminUsers` | Login usernames allowed to sign in to AccountWeb. Empty = first-run setup mode. |
| `AllowRemoteSetup` | Allow first-run setup from non-loopback requests (needed in Docker). Keep `false` otherwise. |

See [AccountWeb/README.md](../AccountWeb/README.md) for details on `AdminUsers` and first-run setup.

### AccountTestClient (`config/AccountTestClient/`)

| Key | Description |
|-----|-------------|
| `AppName` | Application name used in logs. |
| `EnableLogging` | Turns logging on or off. |
| `AccountServer.BaseUrl` | Base URL of the AccountServer. |
| `AccountServer.ClientId` | OAuth2 client id. |
| `AccountServer.ClientSecret` | OAuth2 client secret. |
| `AccountServer.Scope` | OAuth2 scope, for example `read write`. |

## 4. Selecting the environment

- Set `DOTNET_ENVIRONMENT` (or pass `--environment <Name>`) to choose the environment, for example
  `DOTNET_ENVIRONMENT=Development`. The program then reads `Config/appsettings.<Name>.json`.
- The programs are ASP.NET Core apps, so `ASPNETCORE_ENVIRONMENT` is accepted as well. On .NET 7 and
  later, `DOTNET_ENVIRONMENT` takes precedence over `ASPNETCORE_ENVIRONMENT` when both are set, so
  set only one of them to avoid loading an unexpected `Config/appsettings.<Environment>.json`.
- If nothing is set, the environment is `Production`.
- Settings are read once at startup. After changing a file (or the environment), rebuild/restart
  the program; running programs do not pick up changes.

On startup each program logs which file it loads and warns if the file is missing.

## 5. Docker

`docker-compose.yml` uses two variables (see `.env.example`; copy it to `.env`):

| Variable | Default | Meaning |
|----------|---------|---------|
| `APP_CONFIG_PATH` | `./config` | Host folder holding the per-service config subfolders. |
| `DOTNET_ENVIRONMENT` | `Production` | Environment for all services. |

Runtime config is never baked into the images (the Dockerfiles delete `Config/` from the publish
output). Instead each service gets **only its own** subfolder, mounted read-only at `/app/Config`:

```yaml
accountserver:
  volumes:
    - ${APP_CONFIG_PATH:-./config}/AccountServer:/app/Config:ro
accountweb:
  volumes:
    - ${APP_CONFIG_PATH:-./config}/AccountWeb:/app/Config:ro
```

So for a compose run, create `config/AccountServer/appsettings.Production.json` and
`config/AccountWeb/appsettings.Production.json` (or point `APP_CONFIG_PATH` at another folder with the
same layout). AccountTestClient is not part of the compose setup.

Server deploy: the GitHub workflow `.github/workflows/accountserver_deploy.yml` deploys
AccountServer (staging and production) with `config_path: "~/accountserver-config/"`. The runtime
config file must exist in `~/accountserver-config/` on the target server; it is mounted into the
container and never comes from the repository.

## 6. Warning: credentials

> **Runtime files contain credentials (database passwords, OAuth2 client secrets, mail settings).
> Never commit or share them.**
>
> - `config/**/appsettings.*.json` (the files without `.example`)
> - Local build and publish output: `bin/.../Config/appsettings.*.json` (and any publish folder),
>   which contains a copy of those files
> - The server folder `~/accountserver-config/`
>
> Only the `*.json.example` templates, with empty secrets, belong in the repository. The
> `.gitignore` excludes the runtime files, but do not force-add them, and do not hand out zipped
> build/publish folders.
