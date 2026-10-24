#!/usr/bin/env bash
set -euo pipefail
repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
cd "$repo_root"
# The bind-mounted folder (PLAYVIA_STORAGE_HOST_DIR) is created root-owned; the application runs as this user.
storage_root=/var/lib/playvia
sudo mkdir -p "$storage_root/incoming" "$storage_root/artifacts" "$storage_root/workspaces"
sudo chown -R "$(id -u):$(id -g)" "$storage_root"
dotnet tool restore
dotnet restore src/PlayVia/PlayVia.slnx
npm --prefix src/PlayVia/PlayVia.React ci
bash src/infrastructure/scripts/migrate.sh
