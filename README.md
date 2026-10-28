# PlayVia

The initial architecture: a .NET 10 API with independent Domain, Application and
Infrastructure projects, plus a Vite React TypeScript frontend.

## Start developing

Your computer needs **VS Code**, the **Dev Containers** extension, and **Docker
Desktop** (Linux containers) or Docker Engine with Compose v2. .NET, Node, npm
and Git are installed inside the development container. PostgreSQL starts as a
separate service; bootstrap restores EF CLI and applies migrations automatically.

1. Extract or clone the repository and open its **root folder** in VS Code.
2. Run **Dev Containers: Reopen in Container** from the command palette.
3. Wait for container setup and package restore to finish.
4. Run **Tasks: Run Task → PlayVia: dev**.
5. When the API and React development server are ready, VS Code opens Swagger UI
   and the web app in your default browser.

The starter page shows **Healthy** when React can reach the API. Swagger UI is
available at <http://localhost:8080>. Database readiness:
<http://localhost:8080/api/health>. Process liveness:
<http://localhost:8080/api/health/live>. Development OpenAPI JSON:
<http://localhost:8080/openapi/v1.json>.

For a repository on GitHub, **Dev Containers: Clone Repository in Container
Volume…** avoids host Git installation and stores source in a Linux volume.
Always open the repository root, not just `src/PlayVia`.

## Hot reload and debugging

- **PlayVia: dev** runs `dotnet watch` and Vite in separate terminals. Saving
  C# updates or restarts the API; React changes use Vite Fast Refresh.
- **F5 → PlayVia: API debug + React** builds and launches the API under the
  debugger and starts Vite. Stopping F5 also stops the React server it started.
  Stop the API watch task first: both use port 8080.
- **PlayVia: attach to API (dotnet watch)** attaches to an existing session.
  Select the **PlayVia.Api** process. Reattach if watch restarts that process.
- **PlayVia: dev** runs independently of F5. Stop its background processes with
  **Tasks: Terminate Task** before starting F5 or after finishing development.

The hot reload workflow also runs from a Dev Container terminal:

```bash
bash src/infrastructure/scripts/dev.sh
```

## Layout

```text
.devcontainer/                  Development environment
.vscode/                        IntelliSense, tasks and debugging
.github/workflows/              Reserved for future CI/CD
src/
  PlayVia/
    PlayVia.slnx
    PlayVia.Domain/             Business rules
    PlayVia.Application/        Use cases and interfaces
    PlayVia.Infrastructure/     Database and external implementations
    PlayVia.Api/                HTTP boundary and DI composition
    PlayVia.React/              React + TypeScript + Vite
  infrastructure/
    compose/                    Development and production Compose
    docker/                     Production multi-stage Dockerfiles
    nginx/                      Frontend serving and API reverse proxy
    scripts/                    Setup, startup and migrations
docs/                           Architecture and workflow notes
```

`PlayVia.Infrastructure` is a C# project; `src/infrastructure` contains
operational configuration. See [architecture.md](docs/architecture.md).

## Verify changes

Use **Tasks: Run Task → PlayVia: verify**, or run inside the Dev Container:

```bash
dotnet build src/PlayVia/PlayVia.slnx --configuration Release
npm --prefix src/PlayVia/PlayVia.React run build
npm --prefix src/PlayVia/PlayVia.React run lint
npm --prefix src/PlayVia/PlayVia.React run format:check
npm --prefix src/PlayVia/PlayVia.React run test
bash src/infrastructure/scripts/ef.sh migrations has-pending-model-changes
```

Format with `npm --prefix src/PlayVia/PlayVia.React run format`. Commit the
lockfile; bootstrap and production Docker builds use `npm ci`.

## Production Docker

From the repository root on a machine with Docker and Compose v2:

1. Copy `src/infrastructure/compose/.env.example` to `.env.prod` in the same folder.
2. Set a unique `POSTGRES_PASSWORD` in `.env.prod`. The file is ignored by Git.
3. Build and start the stack:

```bash
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml up -d --build
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml ps -a
curl http://localhost:8088/api/health
```

PostgreSQL must be healthy, then the one-shot `migrations` container applies
pending migrations successfully, then the API starts. An exited migration
container with exit code 0 is expected.

Open <http://localhost:8088>. Nginx serves compiled React and proxies `/api/`
to the backend. The default port is 8088, bound to localhost. Set
`PLAYVIA_HTTP_PORT` and `PLAYVIA_HTTP_BIND` in your shell to change it. Public
deployment connects this HTTP entry point to a deployment-specific TLS reverse
proxy, which is outside this initial scaffold.

Stop the stack:

```bash
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml down
```

Production uses ASP.NET runtime, Nginx and PostgreSQL containers. The migration
job runs the same API image with `--migrate` and exits; it needs no SDK or EF CLI.
The SDK and Node are build stages; deployment does not require the Dev Container
or host language runtimes.

## Database

PostgreSQL 18 and EF Core 10 are configured. Infrastructure owns
`PlayViaDbContext`, the Npgsql provider and migrations. Domain and Application
still have no EF Core dependencies. Development and production use separate
persistent volumes; neither database publishes a host port.

The baseline migration creates EF's `__EFMigrationsHistory` metadata table. It
adds no business tables. The game/server/user schema will be implemented next.

Inside the Dev Container, apply future migrations using **PlayVia: migrate
database** or:

```bash
bash src/infrastructure/scripts/migrate.sh
```

See [database.md](docs/database.md) for credentials, schema changes and database
operations, and [development.md](docs/development.md) for troubleshooting.
Billing is still deferred. Game servers can be created, started, stopped and
deleted with the development-only **Test** hosting mode (Docker on the API
machine) and followed on **My Servers**; see
[business-logic.md](docs/business-logic.md) and
[development.md](docs/development.md#test-hosting-and-my-servers). The server details page
(`/my-servers/<id>`), the adapter and feature registry, Minecraft metrics, mod and
world management, restart/stop modes and configuration changes are described in
[adapters-and-server-management.md](docs/adapters-and-server-management.md).
Authentication with
email confirmation is now available; see [authentication.md](docs/authentication.md)
for its endpoints and SMTP configuration.
