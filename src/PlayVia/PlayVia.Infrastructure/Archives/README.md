# Archives

Archives implement the application-owned `IPackageArchiveReader`.
`ZipPackageArchiveReader` inspects ZIP metadata before extraction, then streams
each file into a workspace while counting the bytes actually expanded. It
rejects unsafe or ambiguous paths, duplicate and case- or normalization-colliding
names, symbolic links and special files, malformed or encrypted entries, and
anything beyond the configured `PackageLimits`. The caller owns the archive
stream; the reader never disposes it.
