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

---

# After (.NET 11)

Recorded after the ACC-23 upgrade. Test projects target `net11.0`;
AccountClient.Tests also runs on `net10.0`. Source: `./coverage.sh` (exit code 0, SDK 11.0.x).

## .NET tests

| Project | Total | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: | ---: |
| AccountCommon.Tests | 46 | 46 | 0 | 0 |
| AccountClient.Tests (net11.0 + net10.0) | 128 | 128 | 0 | 0 |
| AccountServer.Tests | 85 | 85 | 0 | 0 |
| AccountWeb.Tests | 143 | 143 | 0 | 0 |
| **Total** | **402** | **402** | **0** | **0** |

AccountClient.Tests count doubled (64 -> 128) because the project now multi-targets `net10.0;net11.0`, so every test runs once per target framework.

After total (402) = baseline (338) + the extra net10.0 AccountClient.Tests run (64).

## Vitest (AccountWeb front end)

94 tests passed (94), in 11 test files.

## Coverage (`coverage/Summary.txt`)

- Line coverage: 100% (1292 of 1292 coverable lines)
- Branch coverage: 97.5% (474 of 486)
- Method coverage: 100% (224 of 224)

Coverage is equal to the baseline.

## docker compose build / up / down

**Not run.** The `docker` CLI is not installed in this environment
(`docker: command not found`), so the `accountserver` and `accountweb` image
builds and the port 8080 start check could not be verified here and must be
confirmed in a Docker-enabled environment (e.g. CI) before merge.

## PR description

**ACC-23: upgrade to .NET 11**

Upgrades all projects, tests, Dockerfiles, GitHub workflows and the Azure pipeline to .NET 11; adds `global.json` and a root `Directory.Build.props`.

| Metric | Before | After |
| --- | --- | --- |
| AccountCommon.Tests | 46/46 | 46/46 |
| AccountClient.Tests | 64/64 | 128/128 (net10.0 + net11.0) |
| AccountServer.Tests | 85/85 | 85/85 |
| AccountWeb.Tests | 143/143 | 143/143 |
| Total .NET tests | 338 | 402 |
| Vitest | 94 | 94 |
| Line coverage | 100% | 100% |
| Branch coverage | 97.5% | 97.5% |
| Docker build/up | not run | not run (no Docker CLI available) |

Notes:
- .NET 11 is STS (approved).
- DarkFactor.Common.Lib 1.11.0 and DarkFactor.MailClient.Lib 1.1.1 deliberately stay on their net10 builds.
- AccountClient 1.7.0 must be published with the `accountclient_deploy` workflow after merge.
