# PlayVia

The initial architecture: a .NET 10 API with independent Domain, Application and
Infrastructure projects, plus a Vite React TypeScript frontend.

## Start developing

Your computer needs **VS Code**, the **Dev Containers** extension, and **Docker
Desktop** (Linux containers) or Docker Engine with Compose v2. .NET, Node, npm
and Git are installed inside the development container.

1. Extract or clone the repository and open its **root folder** in VS Code.
2. Run **Dev Containers: Reopen in Container** from the command palette.
3. Wait for container setup and package restore to finish.
4. Run **Tasks: Run Task → PlayVia: dev**.
5. Open <http://localhost:5173> through VS Code's Ports panel.

The starter page shows **Healthy** when React can reach the API. Direct health:
<http://localhost:8080/api/health>. Development OpenAPI JSON:
<http://localhost:8080/openapi/v1.json>.

For a repository on GitHub, **Dev Containers: Clone Repository in Container
Volume…** avoids host Git installation and stores source in a Linux volume.
Always open the repository root, not just `src/PlayVia`.

## Hot reload and debugging

- **PlayVia: dev** runs `dotnet watch` and Vite in separate terminals. Saving
  C# updates or restarts the API; React changes use Vite Fast Refresh.
- **F5 → PlayVia: API debug + React** builds and launches the API under the
  debugger and starts Vite. Stop the API watch task first: both use port 8080.
- **PlayVia: attach to API (dotnet watch)** attaches to an existing session.
  Select the **PlayVia.Api** process. Reattach if watch restarts that process.
- Stop background processes with **Tasks: Terminate Task**. Stopping F5 ends
  its API process; the React task continues until terminated.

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
    scripts/                    Setup and process startup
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
```

Format with `npm --prefix src/PlayVia/PlayVia.React run format`. Commit the
lockfile; bootstrap and production Docker builds use `npm ci`.

## Production Docker

From the repository root on a machine with Docker and Compose v2:

```bash
docker compose -f src/infrastructure/compose/compose.prod.yml up -d --build
docker compose -f src/infrastructure/compose/compose.prod.yml ps
curl http://localhost:8088/api/health
```

Open <http://localhost:8088>. Nginx serves compiled React and proxies `/api/`
to the backend. The default port is 8088, bound to localhost. Set
`PLAYVIA_HTTP_PORT` and `PLAYVIA_HTTP_BIND` in your shell to change it. Public
deployment connects this HTTP entry point to a deployment-specific TLS reverse
proxy, which is outside this initial scaffold.

Stop the stack:

```bash
docker compose -f src/infrastructure/compose/compose.prod.yml down
```

Production uses only the ASP.NET runtime and Nginx. The SDK and Node are build
stages; deployment does not require the Dev Container or host language runtimes.

This checkpoint intentionally contains no EF Core, PostgreSQL, Redis,
authentication, billing, game server orchestration or invented domain entities.
The health endpoint checks the running API; dependency checks come with those
dependencies. See [development.md](docs/development.md) for troubleshooting.
