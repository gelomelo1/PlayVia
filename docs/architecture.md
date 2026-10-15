# Architecture

Backend references point toward the business logic. Application defines
interfaces; Infrastructure implements them; API composes services using DI.

| Project                | Project references          | Responsibility                             |
| ---------------------- | --------------------------- | ------------------------------------------ |
| PlayVia.Domain         | None                        | Entities, value objects and business rules |
| PlayVia.Application    | Domain                      | Use cases and interfaces                   |
| PlayVia.Infrastructure | Application, Domain         | Database and external integrations         |
| PlayVia.Api            | Application, Infrastructure | HTTP endpoints and composition             |
| PlayVia.React          | No .NET references          | Browser UI and HTTP client                 |

```mermaid
flowchart TD
  React["PlayVia.React"] -->|HTTP| API["PlayVia.Api"]
  API --> Application["PlayVia.Application"]
  API --> Infrastructure["PlayVia.Infrastructure"]
  Infrastructure --> Application
  Application --> Domain["PlayVia.Domain"]
  Infrastructure --> Domain
```

The React arrow describes communication; backend arrows describe project
references. Domain has no ASP.NET, EF Core or deployment dependencies.

Domain and Application contain no invented entities or generic repository framework.
Infrastructure now owns EF Core, Npgsql, `PlayViaDbContext` and migrations.
Empty folders retained with `.gitkeep` establish boundaries. Controllers will
be added with real features. Readiness includes database connectivity; process
liveness is exposed separately.

## Environments

| Environment        | Processes and tools                                               |
| ------------------ | ----------------------------------------------------------------- |
| Host               | VS Code, Dev Containers extension, Docker                         |
| Dev Container      | .NET 10 SDK, EF CLI, Node 22, npm, Git, extensions, Docker CLI    |
| Development app    | `dotnet watch` on 8080, Vite on 5173; separate PostgreSQL service |
| Production build   | .NET SDK compiles API; Node compiles React                        |
| Production runtime | ASP.NET runtime, Nginx and PostgreSQL; one-shot API migration job |

Official Dev Container Features install development tools. Production
multi-stage Dockerfiles do not reference `.devcontainer` or development Compose.

The browser uses relative `/api/…` paths. Vite proxies to `127.0.0.1:8080` during
development; Nginx proxies to `backend:8080` in production. This same-origin
setup requires no separate frontend API URL or permissive CORS policy. Nginx
uses Docker DNS to re-resolve the backend after container replacement.

`global.json` selects stable .NET 10 SDKs and allows the latest installed .NET 10
feature band. The frontend lockfile fixes npm dependencies. SDK and image tags
follow stable major lines; digest pinning can be introduced with CI/CD.

## Authentication

The API uses ASP.NET Core Identity with PostgreSQL, secure HTTP-only cookie
sessions, antiforgery protection for state-changing requests, and confirmed
email required before sign-in. The Application project owns auth and email
interfaces; Infrastructure implements Identity, email-first registration, SMTP
delivery and Hangfire jobs. See [authentication.md](authentication.md).

## Persistence boundary

The API calls `AddInfrastructure` for scoped DbContext registration. The
connection string is read from `ConnectionStrings:PlayVia` when supplied,
otherwise it is built from `Database` settings. Production receives those fields
from environment variables, keeping credentials out of committed JSON files.
A design-time factory reads the same environment variables for EF CLI.

Normal API startup does not run migrations. Production Compose runs the image
with `--migrate` as a separate job and gates backend startup on its exit code.
Development bootstrap applies migrations after the database healthcheck passes.
