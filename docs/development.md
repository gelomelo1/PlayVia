# Development

Open the repository root and reopen it in the Dev Container. VS Code reads
`.devcontainer/devcontainer.json`, uses the service under
`src/infrastructure/compose/compose.dev.yml`, applies its Features, installs C#
Dev Kit, ESLint and Prettier, then runs `bootstrap.sh` to restore packages and EF CLI and apply migrations.
PostgreSQL starts as a separate Compose service with a persistent volume.
When the API and React development server become ready, VS Code opens both in
your default browser: Swagger UI at `http://localhost:8080` and the React app at
`http://localhost:5173`.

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
installed compiler. EF CLI is restored from `.config/dotnet-tools.json`.

| Address | Purpose |
| --- | --- |
| http://localhost:5173 | React development app |
| http://localhost:8080 | Swagger UI (Development only) |
| http://localhost:5173/api/health | API request through Vite |
| http://localhost:8080/api/health | API readiness, including PostgreSQL |
| http://localhost:8080/api/health/live | API process liveness |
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

F5 starts the API directly under the debugger and starts a dedicated React dev
server. Stopping F5 also stops that React server. The **PlayVia: dev** watch
task is independent and must be stopped separately. Do not start both API
servers on port 8080 simultaneously.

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

Create `.env.prod` from the example and set `POSTGRES_PASSWORD` first.

From the repository root, including inside the Dev Container using the host
Docker engine:

```bash
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml config --quiet
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml up -d --build
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml ps -a
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml logs migrations backend frontend
```

Open `http://localhost:8088` on the **Docker host**. A Dev Container's own
`localhost:8088` refers to that development container. The production frontend
healthcheck verifies its `/api/health` path reaches the backend.

## Database setup and troubleshooting

The Dev Container inherits its database settings from development Compose.
No host PostgreSQL installation is required. If EF CLI is missing, run
`dotnet tool restore`. Use **PlayVia: migrate database** after adding migrations.
See [database.md](database.md) for the schema workflow.

A readiness HTTP 503 with liveness HTTP 200 means the API runs but cannot reach
the database. Check the database service and migration logs. A failed production
migration blocks the backend; an exited migration container with exit code 0 is
normal. Changing PostgreSQL initialization credentials in the env file does not
change the password of a role already stored in an existing data volume.
