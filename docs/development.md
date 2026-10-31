# Development

Before creating or reopening the Dev Container, create the local Compose
environment file from its template and add your IGDB credentials:

```bash
cp src/infrastructure/compose/.env.dev.example src/infrastructure/compose/.env.dev
```

Edit `src/infrastructure/compose/.env.dev` and set `IGDB__ClientId` and
`IGDB__ClientSecret`. Compose loads this file into the development container;
it is ignored by Git, so the credentials persist on your machine across
container recreations without being committed.

Open the repository root and reopen it in the Dev Container. VS Code reads
`.devcontainer/devcontainer.json`, uses the service under
`src/infrastructure/compose/compose.dev.yml`, applies its Features, installs C#
Dev Kit, ESLint and Prettier, then runs `bootstrap.sh` to restore packages and EF CLI and apply migrations.
PostgreSQL starts as a separate Compose service with a persistent volume.
When the API and React development server become ready, VS Code opens both in
your default browser: Swagger UI at `http://localhost:8080` and the React app at
`http://localhost:5173`.

## Local email testing

Development Compose runs Mailpit as a local SMTP capture server. Generate its
development CA and server certificate before creating or rebuilding the
Dev Container:

```bash
bash src/infrastructure/scripts/generate-mailpit-certs.sh
```

The generated CA and private keys are ignored by Git. Reopen or rebuild the
Dev Container so Compose mounts the certificates and `update-ca-certificates`
trusts the CA inside the API container. Revocation checking is disabled for
this local SMTP connection because the generated certificates do not publish a
CRL; certificate chain, hostname, and validity checks remain enabled. The API
connects to Mailpit over STARTTLS at `mailpit:1025`; open <http://localhost:8025>
to view captured messages. Do not reuse these development certificates outside
the local development environment.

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

| Address                               | Purpose                             |
| ------------------------------------- | ----------------------------------- |
| http://localhost:5173                 | React development app               |
| http://localhost:8080                 | Swagger UI (Development only)       |
| http://localhost:5173/api/health      | API request through Vite            |
| http://localhost:8080/api/health      | API readiness, including PostgreSQL |
| http://localhost:8080/api/health/live | API process liveness                |
| http://localhost:8080/openapi/v1.json | Development OpenAPI JSON            |
| http://localhost:8088                 | Production Docker stack             |

Use the Ports panel's address if VS Code forwards a different host port.
The production backend exposes no host port. OpenAPI is mapped only in
Development.

## Game catalog metadata

The public `GET /api/games` and `GET /api/games/{id}` endpoints use active
database game records and enrich them through IGDB. For development, configure
the credentials in `src/infrastructure/compose/.env.dev` as described above.
After changing them, recreate the Dev Container so Compose passes the updated
environment to the API. In production, configure `IGDB_CLIENT_ID` and
`IGDB_CLIENT_SECRET` in the production environment file; Compose maps them to
the API's `IGDB__ClientId` and `IGDB__ClientSecret` settings. These credentials
are server-only; do not add them to React configuration or commit populated
environment files.

If games are active but IGDB credentials are missing or the provider is
unavailable, the API returns a gateway error rather than fabricated metadata.

Regenerate the frontend API client while the development API is running
(`npm run generate:api` runs the same `npx orval` command):

```bash
cd src/PlayVia/PlayVia.React
npx orval --config orval.config.ts --formatter prettier
```

Generated files under `src/api/generated` are committed and never edited by hand.

## Local artifact storage and sample data

Uploaded package files are stored on the local filesystem. Compose bind-mounts
a host folder at `/var/lib/playvia`, so you can inspect the files from your host. `.env.dev` (template:
`.env.dev.example`) points three settings at folders inside it. They must be
absolute, separate and not nested:

| Variable                            | Default in the Dev Container  | Purpose                               |
| ----------------------------------- | ----------------------------- | ------------------------------------- |
| `Storage__UploadSourceDirectory`    | `/var/lib/playvia/incoming`   | Incoming ZIPs, such as the sample     |
| `Storage__ArtifactStorageDirectory` | `/var/lib/playvia/artifacts`  | Content-addressed file blobs          |
| `Storage__WorkspaceDirectory`       | `/var/lib/playvia/workspaces` | Disposable per-upload working folders |

The host folder behind the mount is `PLAYVIA_STORAGE_HOST_DIR` in `.env.dev`
(for example `E:\app\playvia`), applied through `compose.storage.yml`. The folder
and its `incoming`, `artifacts` and `workspaces` subfolders must exist before the
Dev Container starts. The `Storage__*` paths always stay container paths under
`/var/lib/playvia`.

Package limits and smoke-test timeouts (`VersionUpload__*`) and Docker runtime
settings (`ContainerRuntime__*`) have defaults and can be overridden the same
way; see [business-logic.md](business-logic.md). Rebuild the Dev Container after
changing compose or env files. Production storage wiring is a later step.

The development sample version is created through the real upload pipeline,
including a Docker Compose smoke test that starts the sample Minecraft server
image, so seeding needs a working Docker daemon and internet access to pull the
image and can take several minutes the first time. Without Docker the seeder
fails with an explicit message. The seeder uses
`playvia-minecraft-server.zip` from `Storage__UploadSourceDirectory` when
present, otherwise the repository fixture under
`src/PlayVia/PlayVia.Infrastructure/Assets`. To delete the sample versions and
recreate them through the pipeline:

```bash
bash src/infrastructure/scripts/reseed-dev-data.sh
```

Package bind mounts used by the smoke test need the workspace directory to be
visible to the Docker daemon at the same path; named volumes work everywhere.
See the container limitations in [business-logic.md](business-logic.md).

## Test hosting and My Servers

The Create Server wizard can deploy to **Test** hosting: Docker on the machine
that runs the API. It is enabled in `appsettings.Development.json`
(`ServerLifecycle__TestHostingEnabled`) and disabled by default elsewhere,
because it runs package containers on the backend host. Each server keeps its
rendered package in `Storage__ServerDirectory` (default: a `servers` folder
beside `Storage__WorkspaceDirectory`, here `/var/lib/playvia/servers`, created on
first use). Lifecycle operations run as Hangfire jobs on the `servers` queue.

Published game ports are bound to `127.0.0.1` on the Docker host. Inside a Dev
Container that talks to Docker Desktop, PlayVia reaches them only through
`host.docker.internal`: set `ContainerRuntime__ProbeHost=host.docker.internal`
in `.env.dev` so game monitoring (Minecraft player counts) works. Readiness uses
the image's health check when it declares one and is unaffected. Players on the
Docker host connect to the published port shown by `docker ps`.


## Server details and management

Open a server from **My Servers → Details** (`/my-servers/<id>`). Live metrics,
the game console, mods, worlds and configuration changes work for Test hosting
when the server's definition version verified the feature. The development
sample definition has four versions: `0.1.0-dev` (Vanilla, latest), `0.2.0-dev`
(Vanilla with the administration features and the MOTD), `0.2.0-dev-fabric`
(Fabric on the latest release, adds mod management) and `0.3.0-dev-paper`
(the latest Paper). Seeding verifies their
features; a sample version created before the registry existed is verified in
place without uploading it again. Backups are a labelled mock. See
[adapters-and-server-management.md](adapters-and-server-management.md).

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
