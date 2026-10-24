# Workspaces

Workspaces implement the application-owned `IWorkspaceProvider` and
`IWorkspaceDirectory`. `LocalWorkspaceProvider` creates one disposable,
operation-specific directory under `Storage:WorkspaceDirectory` for extracted or
rendered package files; `LocalWorkspaceDirectory` keeps package files in
`content/` and runtime-owned files in `control/`, only accepts normalized
package-relative paths, and deletes everything when disposed.
