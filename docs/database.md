# PostgreSQL and EF Core

The database foundation uses PostgreSQL 18, EF Core 10 and Npgsql.
All EF code and migrations live in `PlayVia.Infrastructure`; Domain and
Application remain independent of persistence packages.

## What exists

- `Persistence/PlayViaDbContext.cs`: scoped EF context for ASP.NET Identity and
  the domain entities.
- `DependencyInjection.cs`: `AddInfrastructure` registers the context.
- `Persistence/PlayViaDbContextFactory.cs`: EF CLI design-time factory.
- `Persistence/Migrations/`: initial Identity and business schema, audit-user
  columns, migration designers and model snapshot.
- `.config/dotnet-tools.json`: pinned local `dotnet-ef` tool.
- Development and production PostgreSQL services with separate persistent volumes.
- `/api/health`: readiness including database connectivity.
- `/api/health/live`: process liveness, independent of PostgreSQL availability.
- Server lifecycle tables: `ServerInstances`, `ServerOperations` (with persisted
  stage, status message and safe issues), `ServerDrafts`, and the
  `HostingProviders` reference data; `DeploymentTargets.HostingMode` names the
  hosting mode.
- Hangfire uses the same PostgreSQL database and creates its own job-storage
  schema when the API starts; EF migrations do not manage that schema.

All Guid primary keys use UUIDv7 generation in EF Core and PostgreSQL 18's
`uuidv7()` database default. Foreign keys are not assigned UUID defaults.
`Entity` includes optional `CreatedByUserId` and `UpdatedByUserId` audit fields
with centrally configured optional user navigations.
Resources that implement `IOwnedEntity` also have an `OwnerUserId`; shared
records are not implicitly owned by their creator. ASP.NET Identity's
`AspNetUserLogins` table stores external provider/key pairs linked to users,
providing the schema for future Google, Facebook or other external sign-in
providers.

## Development

Rebuild the Dev Container after incorporating these changes. VS Code starts
PostgreSQL, waits for its healthcheck, attaches the development container, then
bootstrap restores packages and EF CLI and applies migrations.

| Setting | Development value |
| --- | --- |
| Host from the Dev Container | `database` |
| Port | `5432` |
| Database | `playvia` |
| Username | `playvia` |
| Password | `playvia-dev` (development only) |
| Volume key | `postgres-dev-data` |

PostgreSQL's port is internal to the Compose network. The API and EF CLI inherit
the configuration from development Compose. No host PostgreSQL, SDK or EF CLI
installation is needed.

After adding a new migration, run **Tasks: Run Task → PlayVia: migrate database**
or, from the Dev Container terminal:

```bash
bash src/infrastructure/scripts/migrate.sh
```

The wrapper also runs the API's `--migrate` mode after applying EF migrations,
which provisions the platform account using the configured email sender.
When `ASPNETCORE_ENVIRONMENT=Development`, it also ensures a sample IGDB game
(`121`) and a public, published PlayVia server definition exist, and creates the
sample version through the version upload pipeline (real validation, Docker
smoke test and file storage; see [development.md](development.md)). These sample
records are created only by the development migration workflow and are not
seeded in production.

To add business tables:

1. Add entities to Domain and their EF configurations to Infrastructure.
2. Add the required DbSets and register their configurations in `OnModelCreating`
   using `modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlayViaDbContext).Assembly)`.
   Review relationship mappings before creating the migration.
3. Create and inspect a migration:

```bash
bash src/infrastructure/scripts/ef.sh migrations add AddInitialBusinessTables --output-dir Persistence/Migrations
```

4. Apply it with `migrate.sh`; commit both migration files and the model snapshot.
5. Verify the model has no uncommitted schema changes:

```bash
bash src/infrastructure/scripts/ef.sh migrations has-pending-model-changes
```

The wrappers set Infrastructure as the migration project and API as the startup
project. The API does not apply migrations during ordinary startup. Bootstrap
does this on initial container creation; future model changes require a new
migration and an explicit update.

## Configuration

The runtime and design-time factory accept either `ConnectionStrings__PlayVia`
or the following environment variables:

```text
Database__Host
Database__Port
Database__Name
Database__Username
Database__Password
```

`ConnectionStrings__PlayVia` takes precedence. The production Compose file
passes individual fields, and Npgsql's connection-string builder safely handles
password delimiters. Missing required settings fail startup. Normal credentials
are never written into committed appsettings files.

Design-time EF reads environment variables directly, so all wrapper commands
should run inside the configured Dev Container. If used elsewhere, provide the
same variables before invoking EF CLI.

## Production

Copy `src/infrastructure/compose/.env.example` to `.env.prod` beside it and set a
unique production password. The example intentionally has an empty password;
Compose refuses to start without one. A password containing `$` can be enclosed
in single quotes in the env file to prevent dotenv interpolation.

From the repository root:

```bash
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml up -d --build
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml ps -a
```

Startup order is PostgreSQL healthy → migration job exits successfully → API
starts. A migration failure prevents API startup. The `migrations` service runs
the same published API image with `--migrate`; it opens no HTTP listener and
requires no SDK, EF CLI or Dev Container. In addition to applying pending EF
migrations, this command ensures the confirmed `PlayVia` platform owner account
exists, using `Email__Smtp__FromAddress` as its email. The default is
`noreply@playvia.com`; if the sender address changes, the account email is
updated on the next migration run. Successful repeated runs apply only pending
migrations and keep the account synchronized.

To use the platform account as `OwnerUserId` when inserting an official server
definition, look up its database ID using the configured sender address:

```sql
SELECT "Id"
FROM "AspNetUsers"
WHERE "Email" = 'noreply@playvia.com';
```

Replace the example address if `SMTP_FROM_ADDRESS` is overridden.

Inspect migration logs:

```bash
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml logs migrations
```

To explicitly reapply pending migrations without launching the API:

```bash
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml run --rm migrations
```

PostgreSQL has no published host port. Production data is stored in the
`postgres-data` volume, mounted at `/var/lib/postgresql` for the PostgreSQL 18
image layout. Rebuilding application images does not replace the database data.
`docker compose down` preserves named volumes. Avoid `down -v` unless you intend
to delete their data.

Changing `POSTGRES_PASSWORD` in `.env.prod` does not rotate an existing database
role's password; PostgreSQL initialization settings apply to a new data volume.
Do not change the database/user/password fields on an existing deployment
without also updating the corresponding database configuration.

## Database console and backup

Open the production database console from a Docker host, using the configured
database and role names (the commands below show the defaults):

```bash
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml exec database psql -U playvia -d playvia
```

In psql, `\dt` lists tables and `\q` exits. `__EFMigrationsHistory` records the
applied migrations, including the Identity and business schema migrations.

Create a custom-format backup from a Bash shell on the Docker host:

```bash
docker compose --env-file src/infrastructure/compose/.env.prod -f src/infrastructure/compose/compose.prod.yml exec -T database pg_dump -U playvia -d playvia -Fc > playvia-backup.dump
```

Named volumes preserve data across container recreation; maintain database
backups separately before applying schema changes to a populated deployment.
