#!/usr/bin/env bash
set -euo pipefail
repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
cd "$repo_root"
dotnet restore src/PlayVia/PlayVia.slnx
npm --prefix src/PlayVia/PlayVia.React ci
