# DTOs

Data transfer objects define the minimal data an application use case accepts
or returns. Design response DTOs around their consuming use case rather than
mirroring database entities, and always include the resource `Id` in queried
resource DTOs. API responses must never expose EF entities or database schemas.

`VersionUploads` holds the version upload pipeline's request, result, issue, manifest, package, storage and container contracts, including parsed configuration-field rules and `PackageLimits`. Create Server field DTOs return only the use-case contract, including defaults, required status and error messages, choice options, regex and range constraints, and optional validation messages.

`Servers` holds the My Servers, server-operation and draft API contracts
(`ServerCardDto`, `ServerOperationProgressDto`, `MyServersOverviewDto`,
`ServerDraftDto` and the request DTOs), `ServerOperationStages` (stable stage
codes, per-type stage plans and safe messages), `ServerLifecycleOptions`, and the
internal deployment, monitoring and persistence-boundary models.
