# Interfaces

Interfaces define application contracts and abstractions the application needs from outer layers. For example, `IGameService` can describe game-related use cases for an API controller, while `IApplicationDbContext` can expose the EF Core sets and save operation needed by those use cases.

Keep `IGameService` here and its `GameService` implementation in `Services`. Avoid repository interfaces that merely wrap `DbSet` operations; use the application-owned `IApplicationDbContext` abstraction, implemented by Infrastructure, when an application service needs persistence.

The version upload pipeline's contracts also live here: `IVersionUploadPipeline`, the progress and status contracts, `IArtifactBlobStore`, `IContainerRuntime`, `IWorkspaceProvider`, `IPackageArchiveReader`, and the manifest-processing interfaces. `IVersionUploadRepository` is a purpose-built transaction boundary for saving an upload atomically, not a `DbSet` wrapper; Infrastructure implements the storage, runtime, workspace, archive and persistence contracts.

Server lifecycle contracts: `IServerLifecycleService`, `IServerLifecyclePipeline`,
`IServerOperationDispatcher`, `IServerOperationProgressReporter`,
`IServerOperationRecoveryJob`, the purpose-built `IServerLifecycleRepository`,
`IMyServersRepository` and `IServerDraftRepository`, `IServerWorkspaceStore`,
the deployment extension points `IDeploymentStrategy`, `IDeploymentStrategyResolver`,
`IHostingProvider` and `IInfrastructureProvisioner` (no provider integration
exists yet), and monitoring (`IContainerMonitor`, `IGameMonitor`,
`IGameMonitorRegistry`, `IServerMonitoringService`).
