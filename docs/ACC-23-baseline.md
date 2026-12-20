# ACC-36 baseline (.NET 10)

Recorded before any ACC-36 source change. Test projects target `net10.0`
(built with SDK 11.0.101). Source: `./coverage.sh` (exit code 0).

## .NET tests (`dotnet test AccountServer.sln`)

| Project | Total | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: | ---: |
| AccountCommon.Tests | 46 | 46 | 0 | 0 |
| AccountClient.Tests | 64 | 64 | 0 | 0 |
| AccountServer.Tests | 85 | 85 | 0 | 0 |
| AccountWeb.Tests | 143 | 143 | 0 | 0 |
| **Total** | **338** | **338** | **0** | **0** |

## Vitest (AccountWeb front end)

94 tests passed (94), in 11 test files.

## Coverage (`coverage/Summary.txt`)

- Line coverage: 100% (1292 of 1292 coverable lines)
- Branch coverage: 97.5% (474 of 486)
- Method coverage: 100% (224 of 224)

## docker compose build

**Not run.** The `docker` CLI is not installed in the environment where this
baseline was recorded (and no `docker-up.sh` exists in the repo to show how the
`nuget_username` / `nuget_token` secrets are supplied). The `accountserver` and
`accountweb` image build results are therefore **unknown** and must be recorded
from an environment with Docker.
