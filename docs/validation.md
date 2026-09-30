# Starter validation

Validated on 2026-09-30.

| Check | Result |
| --- | --- |
| .NET solution Release build | Passed, zero warnings and errors |
| API Release publish | Passed |
| React production build on Node 22 | Passed |
| ESLint and Prettier checks on Node 22 | Passed |
| Backend project reference directions | Passed |
| Development and production Compose configuration | Passed |
| Shell script syntax and IDE JSON | Passed |
| API health request directly and through Vite | Passed |
| Development OpenAPI JSON | Passed |
| C# edit applied through `dotnet watch` | Passed |
| React change detected as HMR update and updated module served | Passed |
| Published API health in Production | Passed |
| HEAD request used by production healthcheck | Passed |
| OpenAPI and template sample endpoint absent in Production | Passed |

Frontend checks used Node 22.23.3; backend checks used the stable .NET 10 SDK.
Temporary smoke-check changes were restored before packaging.

Docker is unavailable in the creation environment. The Dev Container could not
be launched, and production Docker images could not be built or run here.
The official Dev Containers CLI also requires Docker to inspect the workspace.
F5, extension installation, browser Fast Refresh rendering and interactive
IntelliSense still need verification in VS Code on your machine. The direct
process checks verify HTTP routing and file-change handling independently.

Run the root README's Dev Container and production Docker workflows for those
remaining environment checks.
