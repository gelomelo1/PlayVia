# Validations

Keep domain- and entity-level rules that determine whether business data is
valid here. For example, `DisplayNamePolicy` validates a domain display name.
`PackagePathPolicy` normalizes and validates a version's package-relative file paths.
`ServerLifecyclePolicy` decides which server operations may be accepted and
which runtime-state transitions are permitted.
DTO and request validation belongs in `Application/Validations`.
