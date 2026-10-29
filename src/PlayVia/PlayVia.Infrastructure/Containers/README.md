# Containers

Containers implement the application-owned `IContainerRuntime` with local
Docker Compose. `DockerComposeRuntime` runs Docker with argument lists and a
scrubbed environment, validates the effective configuration from
`docker compose config`, starts a uniquely named project from a hardened copy,
evaluates readiness probes, and always removes only that project.
`ComposeSourceInspector` rejects `include`, `extends` and `env_file` in the raw
YAML, and `ComposeSecurityPolicy` rejects host-affecting settings and enforces
loopback ports, resource limits, logging and labels. `ContainerRuntimeOptions`
binds the `ContainerRuntime` section; `ProcessRunner` executes external
processes. Docker-specific code stays in this folder.

For Test-mode servers the runtime also creates deployments without starting them
(`CreateAsync`, `docker compose up --no-start`), re-attaches to a deployment from
its durable workspace after a restart (`AttachAsync`), starts existing
containers and reads `docker stats` resource usage.

Server management adds fixed-argument `exec`, utility `run`, `cp`, `kill`,
graceful `stop` and volume listing, and `RecreateAsync`, which never removes
volumes. The security policy rejects fixed volume names. Utility containers
are named, so a utility `run` that times out or is cancelled is removed with
`docker rm --force` instead of being orphaned. `ReadLogsAsync`,
`FollowLogsAsync` and `StartExecSessionAsync` (with a validated `--user`) back
the server log and the real-time sessions; `InteractiveProcess` streams their
output through a bounded channel.

`ProcessRunner` kills the whole process tree on timeout *and* on caller
cancellation, waits (bounded) for it to exit and drains its output. A timeout
returns `TimedOut = true`; caller cancellation throws
`OperationCanceledException` for the caller's token.
