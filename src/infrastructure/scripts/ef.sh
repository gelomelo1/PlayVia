#!/usr/bin/env bash
set -euo pipefail
repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
cd "$repo_root"

dotnet ef "$@" \
  --project src/PlayVia/PlayVia.Infrastructure/PlayVia.Infrastructure.csproj \
  --startup-project src/PlayVia/PlayVia.Api/PlayVia.Api.csproj \
  --context PlayViaDbContext
