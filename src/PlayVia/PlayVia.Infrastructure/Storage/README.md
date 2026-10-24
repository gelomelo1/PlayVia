# Storage

Storage implements the application-owned `IArtifactBlobStore` for permanent,
immutable file content. `LocalFileSystemBlobStore` keeps blobs under
`Storage:ArtifactStorageDirectory` as `sha256/<first-2-hex>/<sha256>`, stages
in-flight content under `.staging/<operationId>/` on the same filesystem so
publication is an atomic rename, verifies existing blobs before reuse, and
removes only unreferenced blobs it created when an upload fails.
`LocalStorageOptions` binds the `Storage` section (`UploadSourceDirectory`,
`ArtifactStorageDirectory`, `WorkspaceDirectory`), which must be absolute,
separate, non-nested directories and are validated on first use. An
object-storage implementation can replace this one without changing
Application code.
