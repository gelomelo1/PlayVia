#!/usr/bin/env bash
set -euo pipefail
repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
cd "$repo_root"

cleanup() {
  trap - EXIT INT TERM
  kill "${api_pid:-}" "${react_pid:-}" 2>/dev/null || true
  wait "${api_pid:-}" "${react_pid:-}" 2>/dev/null || true
}
trap cleanup EXIT INT TERM

dotnet watch --non-interactive --project src/PlayVia/PlayVia.Api/PlayVia.Api.csproj run --no-launch-profile --urls http://0.0.0.0:8080 &
api_pid=$!
npm --prefix src/PlayVia/PlayVia.React run dev &
react_pid=$!
wait -n "$api_pid" "$react_pid"
