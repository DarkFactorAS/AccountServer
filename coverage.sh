#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"

rm -rf TestResults coverage

dotnet tool restore

dotnet test AccountServer.sln --settings coverlet.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults

dotnet reportgenerator -reports:"TestResults/**/coverage.cobertura.xml" -targetdir:coverage -reporttypes:"Html;MarkdownSummaryGithub;TextSummary"
cat coverage/Summary.txt
