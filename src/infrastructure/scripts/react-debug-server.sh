#!/usr/bin/env bash
set -euo pipefail

action="${1:?Expected start or stop}"
workspace_root="$(cd "${2:?Expected workspace root}" && pwd)"
port="${3:-5173}"
frontend_dir="$workspace_root/src/PlayVia/PlayVia.React"
vite_entry="$frontend_dir/node_modules/vite/bin/vite.js"
if [[ ! "$port" =~ ^[0-9]+$ ]] || ((port < 1 || port > 65535)); then
  printf 'Invalid port: %s\n' "$port" >&2
  exit 2
fi
workspace_hash="$(printf '%s:%s' "$workspace_root" "$port" | sha256sum | cut -c1-16)"
pid_file="${TMPDIR:-/tmp}/playvia-react-debug-${UID}-${workspace_hash}.pid"

is_vite_process() {
  local pid="$1"
  [[ -r "/proc/$pid/cmdline" ]] &&
    tr '\0' ' ' <"/proc/$pid/cmdline" | grep -Fq -- "$vite_entry"
}

case "$action" in
  start)
    if [[ -f "$pid_file" ]]; then
      existing_pid="$(<"$pid_file")"
      if [[ "$existing_pid" =~ ^[0-9]+$ ]] &&
        kill -0 "$existing_pid" 2>/dev/null &&
        is_vite_process "$existing_pid"; then
        printf 'PlayVia React debug server is already running (PID %s).\n' "$existing_pid" >&2
        exit 1
      fi
      rm -f "$pid_file"
    fi

    if [[ ! -f "$vite_entry" ]]; then
      printf 'Vite is not installed at %s; run npm install in PlayVia.React.\n' "$vite_entry" >&2
      exit 1
    fi

    printf '%s\n' "$$" >"$pid_file"
    cd "$frontend_dir"
    exec node "$vite_entry" --host 0.0.0.0 --port "$port"
    ;;
  stop)
    if [[ ! -f "$pid_file" ]]; then
      printf 'No F5-started React dev server is recorded.\n'
      exit 0
    fi

    pid="$(<"$pid_file")"
    if [[ ! "$pid" =~ ^[0-9]+$ ]] || ! kill -0 "$pid" 2>/dev/null || ! is_vite_process "$pid"; then
      rm -f "$pid_file"
      printf 'The recorded F5 React dev server is no longer running.\n'
      exit 0
    fi

    kill -TERM "$pid"
    for _ in {1..50}; do
      if ! kill -0 "$pid" 2>/dev/null; then
        rm -f "$pid_file"
        printf 'Stopped F5 React dev server (PID %s).\n' "$pid"
        exit 0
      fi
      sleep 0.1
    done

    printf 'React dev server (PID %s) did not stop after SIGTERM.\n' "$pid" >&2
    exit 1
    ;;
  *)
    printf 'Unknown action: %s (expected start or stop).\n' "$action" >&2
    exit 2
    ;;
esac
