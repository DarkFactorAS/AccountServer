# AccountServer

Back-end account service for DarkFactor applications. External applications authenticate
server-to-server with OAuth2 and then handle their users' account logins through the AccountServer API.

## Projects

| Project | Purpose |
|---------|---------|
| [AccountServer](AccountServer/) | ASP.NET Core API that stores accounts in MariaDB and handles login, 2FA and account administration. |
| [AccountClient](AccountClient/) | Client library (NuGet package) other applications use to call the AccountServer. |
| [AccountCommon](AccountCommon/) | Shared models and argument data used by server and client. |
| [AccountWeb](AccountWeb/) | Admin web front end for creating and editing users. See [AccountWeb/README.md](AccountWeb/README.md). |
| [AccountTestClient](AccountTestClient/) | Test program that exercises the AccountServer through AccountClient. |

## Configuration

All runtime configuration lives in the [`config/`](config/) folder, one subfolder per program.
See [config/README.md](config/README.md) for environments, keys, Docker setup and credential handling.

## Run with Docker

```sh
cp .env.example .env
cp config/AccountServer/appsettings.Production.json.example config/AccountServer/appsettings.Production.json
cp config/AccountWeb/appsettings.Production.json.example config/AccountWeb/appsettings.Production.json
# fill in the credentials, then:
docker volume create accountserver-mariadb   # first time only
export NUGET_USERNAME=... NUGET_TOKEN=...    # build secrets for the private NuGet feed
docker compose up -d
```

AccountServer listens on port 5100, AccountWeb on 5101 and the database on 5505.
