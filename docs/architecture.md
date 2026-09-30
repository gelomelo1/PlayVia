# Architecture

Backend references point toward the business logic. Application defines
interfaces; Infrastructure implements them; API composes services using DI.

| Project | Project references | Responsibility |
| --- | --- | --- |
| PlayVia.Domain | None | Entities, value objects and business rules |
| PlayVia.Application | Domain | Use cases and interfaces |
| PlayVia.Infrastructure | Application, Domain | Database and external integrations |
| PlayVia.Api | Application, Infrastructure | HTTP endpoints and composition |
| PlayVia.React | No .NET references | Browser UI and HTTP client |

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

The libraries contain no fake business entities or generic repository framework.
Empty folders retained with `.gitkeep` establish boundaries. Controllers will
be added with real features; the initial health endpoint uses ASP.NET Core
health-check middleware.

## Environments

| Environment | Processes and tools |
| --- | --- |
| Host | VS Code, Dev Containers extension, Docker |
| Dev Container | .NET 10 SDK, Node 22, npm, Git, extensions, Docker CLI |
| Development app | `dotnet watch` on 8080, Vite on 5173 |
| Production build | .NET SDK compiles API; Node compiles React |
| Production runtime | ASP.NET runtime and Nginx, non-root users |

Official Dev Container Features install development tools. Production
multi-stage Dockerfiles do not reference `.devcontainer` or development Compose.

The browser uses relative `/api/…` paths. Vite proxies to `127.0.0.1:8080` during
development; Nginx proxies to `backend:8080` in production. This same-origin
setup requires no separate frontend API URL or permissive CORS policy. Nginx
uses Docker DNS to re-resolve the backend after container replacement.

`global.json` selects stable .NET 10 SDKs and allows the latest installed .NET 10
feature band. The frontend lockfile fixes npm dependencies. SDK and image tags
follow stable major lines; digest pinning can be introduced with CI/CD.

## Next checkpoint

Implement one concrete feature across Domain, Application, Infrastructure, API
and React. Add meaningful tests around its behavior. Add PostgreSQL, EF Core,
its migrations and EF CLI if that feature requires persistence.
