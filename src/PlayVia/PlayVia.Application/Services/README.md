# Services

Application services implement application use cases and coordinate domain rules with persistence abstractions. For example, `GameService` can create and query `Game` entities using an application-owned `IApplicationDbContext` abstraction.

When the API should depend on a service contract, define `IGameService` in `Interfaces` and implement it here as `GameService`. The API registers the implementation and injects `IGameService` into its controller.

Do not add repository interfaces just to wrap EF Core. Expose the required `DbSet` properties and save operation through `IApplicationDbContext`, then implement that abstraction with the infrastructure `PlayViaDbContext`.

`VersionUploadPipeline` orchestrates the ordered upload stages (validate, inspect, resolve file tokens, smoke test, hash and store, save) and fails fast with safe issues. `UserManifestParser`, `PlayViaTokenScanner`, `PlayViaTokenRenderer`, `PackageTokenResolver`, `ManifestValueResolver`, `PackageRenderer` and `SmokeTestRunner` are its processing stages; `ManifestValueResolver` applies required, regex, numeric range and option validation to submitted values before rendering. These stages depend only on Application interfaces. `IVersionUploadRepository` is a purpose-built transaction boundary rather than a `DbSet` wrapper.

`ServerLifecycleService` accepts create, start, stop, delete and draft-launch
requests: it validates them, persists intent and a Pending `ServerOperation` in
one transaction and dispatches execution. `ServerLifecyclePipeline` executes an
operation through ordered, persisted stages modelled on the upload pipeline
(classified, safe errors; cleanup issues never replace the primary error;
atomic claiming so repeats never repeat side effects), and
`ServerOperationRecoveryJob` re-dispatches stuck pending work and finishes stale
running work. `DeploymentStrategyResolver` selects the `IDeploymentStrategy` of a
hosting mode: `TestDeploymentStrategy` deploys with `IContainerRuntime` on the
backend machine, while `LocalDeploymentStrategy`, `ByocDeploymentStrategy` and
`PlayViaHostedDeploymentStrategy` (via `UnsupportedDeploymentStrategy`) fail
clearly. `ServerConfigurationResolver` validates server configuration with the
manifest field rules. `RuntimeContainerMonitor` (container snapshots through the
strategy), `GameMonitorRegistry` (supported game monitor adapters and
monitoring-configuration parsing) and `ServerMonitoringService` (cached, bounded,
failure-isolated snapshots) implement monitoring. `MyServersService` builds the
My Servers page and `ServerDraftService` manages drafts; `GameMetadataLookup`
batches external game metadata without failing the page.

`Adapters/` holds the adapter catalog (registry seed), the generic
`AdapterConfigurationValidator` and the Minecraft adapter with one class per
feature. `ServerManagementService`, `ServerContentService`,
`ServerCapabilityEvaluator`, `ServerAdministrationService` and
`ServerMetricSamplingJob` implement the server details page.
`ServerTerminalService`/`ServerTerminalSessions` (container command line) and
`ServerConsoleService` (game console) are the transport-independent parts of
the real-time sessions; see docs/adapters-and-server-management.md.
