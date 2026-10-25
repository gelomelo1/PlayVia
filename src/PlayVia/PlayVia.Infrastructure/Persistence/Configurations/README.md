# Configurations

EF Core entity configurations define how domain entities map to database tables. For example, `GameConfiguration` can configure the game name column and its constraints.

`ServerOperationConfiguration` enforces one active operation per instance with a
filtered unique index; `HostingProviderConfiguration` seeds the known (disabled)
providers; `ServerDraftConfiguration` restricts a draft's target to its owner.
