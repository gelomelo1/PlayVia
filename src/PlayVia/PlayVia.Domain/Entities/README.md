# Entities

Entities represent persisted domain records and map to database tables. Keep
only database-mapped entity types here; place domain validation policies in
`Domain/Validations`. For example, `Game` derives from the shared `Entity` base
class and is mapped by Infrastructure persistence configuration. `Artifact` is
global immutable file content, `ServerDefinitionVersionFile` maps a version's
paths to artifacts, and `VersionUploadOperation` records upload status.
`ServerOperation` records a server lifecycle operation and its user-facing
pipeline progress. `HostingProvider` is reference data for infrastructure
provider integrations, independent of a target's hosting mode, and
`ServerDraft` stores resumable Create Server wizard selections without owning
any infrastructure.
`GameAdapter` and `AdapterFeature` are the adapter registry's reference rows,
`ServerDefinitionVersionFeature` stores a version's verified features,
`ServerMetricSample` holds recorded metric observations (no audit fields), and
`ServerBackup` records mock backup requests.
