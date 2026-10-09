# Interfaces

Interfaces define application contracts and abstractions the application needs from outer layers. For example, `IGameService` can describe game-related use cases for an API controller, while `IApplicationDbContext` can expose the EF Core sets and save operation needed by those use cases.

Keep `IGameService` here and its `GameService` implementation in `Services`. Avoid repository interfaces that merely wrap `DbSet` operations; use the application-owned `IApplicationDbContext` abstraction, implemented by Infrastructure, when an application service needs persistence.
