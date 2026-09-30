# Development

Open the repository root and reopen it in the Dev Container. VS Code reads
`.devcontainer/devcontainer.json`, uses the service under
`src/infrastructure/compose/compose.dev.yml`, applies its Features, installs C#
Dev Kit, ESLint and Prettier, then runs `bootstrap.sh` to restore packages.

Check tools from the container terminal:

```bash
dotnet --version
node --version
npm --version
git --version
docker version
docker compose version
```

C# Dev Kit opens `src/PlayVia/PlayVia.slnx`. TypeScript uses the frontend's
installed compiler. EF CLI is deferred until EF Core is needed.

| Address | Purpose |
| --- | --- |
| http://localhost:5173 | React development app |
| http://localhost:5173/api/health | API request through Vite |
| http://localhost:8080/api/health | Direct API health |
| http://localhost:8080/openapi/v1.json | Development OpenAPI JSON |
| http://localhost:8088 | Production Docker stack |

Use the Ports panel's address if VS Code forwards a different host port.
The production backend exposes no host port. OpenAPI is mapped only in
Development.

## Watching and debugging

The **PlayVia: dev** task runs API and React in separate background terminals.
`dotnet watch --non-interactive` applies supported edits and restarts on edits
that require it. Vite handles React Fast Refresh.

Polling is enabled for reliable Windows bind mounts. For a Linux repository
volume, native watchers can be enabled by setting `PLAYVIA_USE_POLLING` and
`DOTNET_USE_POLLING_FILE_WATCHER` to `0` in development Compose and the API watch
task. Rebuild the container after environment configuration changes.

F5 starts the API directly under the debugger. The watch task is the explicit
hot reload workflow. Do not start both APIs on port 8080 simultaneously.

## Troubleshooting

- **Docker unavailable:** start Docker Desktop and select Linux containers.
- **8080 already used:** stop API watch before F5, or stop F5 before watch.
- **API unavailable:** inspect the API task output, wait for startup and refresh
  the page. Check the forwarded API port.
- **Missing IntelliSense:** wait for setup to finish. If restore failed, run
  `bash src/infrastructure/scripts/bootstrap.sh`. Confirm the container is
  attached and C# Dev Kit opened the solution.
- **Packages changed:** run `npm install` in `PlayVia.React` and commit the
  updated lockfile.
- **Container configuration changed:** run **Dev Containers: Rebuild Container**.

## Production checks

From the repository root, including inside the Dev Container using the host
Docker engine:

```bash
docker compose -f src/infrastructure/compose/compose.prod.yml config
docker compose -f src/infrastructure/compose/compose.prod.yml up -d --build
docker compose -f src/infrastructure/compose/compose.prod.yml ps
docker compose -f src/infrastructure/compose/compose.prod.yml logs backend frontend
```

Open `http://localhost:8088` on the **Docker host**. A Dev Container's own
`localhost:8088` refers to that development container. The production frontend
healthcheck verifies its `/api/health` path reaches the backend.
