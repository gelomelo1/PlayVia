#!/usr/bin/env bash
set -euo pipefail
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
bash "$script_dir/ef.sh" database update "$@"
repo_root="$(cd "$script_dir/../../.." && pwd)"
dotnet run \
  --project "$repo_root/src/PlayVia/PlayVia.Api/PlayVia.Api.csproj" \
  --no-launch-profile \
  -- --migrate
