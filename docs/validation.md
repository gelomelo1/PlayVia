# Validation

## Adapter registry and server management — 2026-10-28

| Check | Result |
| --- | --- |
| .NET solution build | Passed, zero errors |
| .NET tests | Passed, 409 passed and zero skipped (Docker integration tests included) |
| EF migration `AddAdapterRegistryAndServerManagement` | Applied to the development database; `has-pending-model-changes` reports none |
| Development seeding | Passed: Vanilla sample verified in place, Fabric sample uploaded through the full pipeline with a real Docker smoke test; 10 and 11 verified features |
| Real-image checks | `rcon-cli --` stops option parsing; GNU `find -printf` and `mv -n -T` available; `docker cp` and `compose run` reach a stopped container's named volume |
| Orval API client regeneration | Passed from the running Development OpenAPI endpoint |
| React TypeScript production build, ESLint, Prettier check | Passed |
| React tests (Vitest) | Passed, 23 tests |

Not verified end to end in a browser against a live Minecraft server: the
console, metrics and content flows were exercised through backend tests with a
fake container runtime and the real-image checks above.

## Implicit field-ID tokens — 2026-10-24

| Check | Result |
| --- | --- |
| .NET solution build | Passed, zero warnings and errors |
| .NET tests | Passed, 267 passed and zero skipped |
| Manifest binding-property rejection and field-ID grammar | Passed |
| Token resolution, unused fields, rendering and sample seeder | Passed |
| React TypeScript production build | Passed |
| React ESLint | Passed |
| Orval API client regeneration | Not needed; no OpenAPI/API DTO contract changed |


## Optional configuration fields — 2026-10-24

Required manifest fields default to `true`; `required: false` permits an empty
value while still applying regex, range, and option membership rules when a
value is supplied. `requiredErrorMessage` provides an optional required-value
message. Frontend validation checks all fields before navigation, and backend
manifest value validation rejects submitted configurations that violate the
same rules.

| Check | Result |
| --- | --- |
| .NET solution build | Passed, zero warnings and errors |
| .NET tests | Passed, 272 passed and zero skipped |
| React TypeScript production build | Passed |
| React ESLint | Passed |
| Orval API client regeneration | Passed from the Development OpenAPI endpoint |

## Configuration field validation — 2026-10-24

| Check | Result |
| --- | --- |
| .NET solution build | Passed, zero warnings and errors |
| .NET tests | Passed, 273 passed and zero skipped |
| Regex compilation and bounded matching | Passed, including timeout behavior |
| Manifest types, defaults, options and custom messages | Passed |
| Development sample manifest and seeder | Passed, including new choice types |
| Orval API client regeneration | Passed from the running Development OpenAPI endpoint |
| React TypeScript production build | Passed |
| React ESLint | Passed |

The Docker-dependent tests ran because the development Docker daemon was
available. These additions extend the existing JSON manifest and do not alter
the relational schema, so no EF migration was required.

## Database foundation — 2026-10-01

| Check | Result |
| --- | --- |
| .NET solution Release build | Passed, zero warnings and errors |
| API Release publish | Passed |
| Pinned local EF CLI restore | Passed |
| EF model matches migration snapshot | Passed, no pending model changes |
| Idempotent PostgreSQL migration SQL generation | Passed |
| Generated SQL on an empty PostgreSQL-compatible database, applied twice | Passed, one migration history row |
| Published production migration runner | Passed in compatibility test |
| Repeated migration runner | Passed, one history row remained |
| Password delimiters through the runtime connection-string builder | Passed |
| Readiness and liveness with database available | Passed, both HTTP 200 |
| Database outage | Readiness HTTP 503, liveness HTTP 200 |
| Development and production Compose configuration | Passed |
| Database health and migration dependency ordering | Passed |
| Required production password | Empty or missing value rejected |
| Separate dev/prod volumes and unpublished database ports | Passed |
| Shell script syntax, editor/tool JSON and layer references | Passed |

Build and EF checks used .NET SDK 10.0.401, EF Core 10.0.12 and Npgsql 10.0.3.
Database compatibility tests used PGlite 0.5.8, a WASM build of PostgreSQL 18.3,
through its PostgreSQL socket interface. This was a temporary validation server,
not a dependency added to PlayVia. Because its socket implementation mishandles
the missing-history-table error with Npgsql, migration-runner tests pre-created
an empty history table. Initial history-table creation was separately verified
by applying EF's generated SQL to a completely empty database.

These checks verify model consistency, migration execution, idempotence and
health behavior. They do not verify native PostgreSQL authentication, Docker
volume durability or the PostgreSQL 18 Docker image lifecycle. Docker is not
available here; full Dev Container and production container builds/runs remain
to be checked on a Docker host. F5 and interactive VS Code extension behavior
also remain host checks.

## Previous starter — 2026-09-30

The original frontend build, ESLint, Prettier, Vite proxy and hot reload checks
passed. This change does not modify frontend application logic. The current
API health endpoint now includes database readiness; process liveness is at
`/api/health/live`.

Use the root README's development and production startup steps for full
container validation, and [database.md](database.md) for migrations and data
operations.
