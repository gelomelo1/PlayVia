# Services

Application services implement application use cases and coordinate domain rules with persistence abstractions. For example, `GameService` can create and query `Game` entities using an application-owned `IApplicationDbContext` abstraction.

When the API should depend on a service contract, define `IGameService` in `Interfaces` and implement it here as `GameService`. The API registers the implementation and injects `IGameService` into its controller.

Do not add repository interfaces just to wrap EF Core. Expose the required `DbSet` properties and save operation through `IApplicationDbContext`, then implement that abstraction with the infrastructure `PlayViaDbContext`.
