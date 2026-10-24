# Services

Application services implement application use cases and coordinate domain rules with persistence abstractions. For example, `GameService` can create and query `Game` entities using an application-owned `IApplicationDbContext` abstraction.

When the API should depend on a service contract, define `IGameService` in `Interfaces` and implement it here as `GameService`. The API registers the implementation and injects `IGameService` into its controller.

Do not add repository interfaces just to wrap EF Core. Expose the required `DbSet` properties and save operation through `IApplicationDbContext`, then implement that abstraction with the infrastructure `PlayViaDbContext`.

`VersionUploadPipeline` orchestrates the ordered upload stages (validate, inspect, resolve file tokens, smoke test, hash and store, save) and fails fast with safe issues. `UserManifestParser`, `PlayViaTokenScanner`, `PlayViaTokenRenderer`, `PackageTokenResolver`, `ManifestValueResolver`, `PackageRenderer` and `SmokeTestRunner` are its processing stages; `ManifestValueResolver` applies required, regex, numeric range and option validation to submitted values before rendering. These stages depend only on Application interfaces. `IVersionUploadRepository` is a purpose-built transaction boundary rather than a `DbSet` wrapper.
