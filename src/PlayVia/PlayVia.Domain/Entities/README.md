# Entities

Entities represent persisted domain records and map to database tables. Keep
only database-mapped entity types here; place domain validation policies in
`Domain/Validations`. For example, `Game` derives from the shared `Entity` base
class and is mapped by Infrastructure persistence configuration. `Artifact` is
global immutable file content, `ServerDefinitionVersionFile` maps a version's
paths to artifacts, and `VersionUploadOperation` records upload status.
