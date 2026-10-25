# Services

Infrastructure services implement application abstractions using external systems. For example, an email sender can implement an application-defined notification interface.

`VersionUploadRepository` implements `IVersionUploadRepository`, the upload pipeline's persistence boundary, and saves a definition, version, artifacts and file mappings in one database transaction. `DatabaseUploadProgressReporter` implements `IUploadProgressReporter` and `IVersionUploadStatusReader` with `VersionUploadOperation` rows, using its own DbContext scope so pipeline rollbacks never lose status. `DevelopmentSampleDataSeeder` creates Development sample data and uploads the sample version only through `IVersionUploadPipeline`; its sample manifest demonstrates regex validation, custom range messages, and the select/autocomplete field types; package tokens use field IDs directly.

The development sample version also receives a Minecraft Server List Ping
monitoring configuration.
