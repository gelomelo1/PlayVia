#!/usr/bin/env bash
# Deletes the development sample data and recreates it from the current seeder,
# without touching migrations.
set -euo pipefail
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$script_dir/../../.." && pwd)"
ASPNETCORE_ENVIRONMENT=Development dotnet run \
  --project "$repo_root/src/PlayVia/PlayVia.Api/PlayVia.Api.csproj" \
  --no-launch-profile \
  -- --reseed-dev-data
