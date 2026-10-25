# Servers

Infrastructure side of the server lifecycle. `ServerLifecycleRepository`
implements `IServerLifecycleRepository`: it accepts new servers and operations
in single transactions (guarded by `ServerLifecyclePolicy`, row versions and the
filtered unique index that allows one active operation per instance), claims
operations atomically and records observed runtime states.
`MyServersRepository` loads all server cards with their latest operation in one
query, and `ServerDraftRepository` stores owner-scoped wizard drafts.
`DatabaseServerOperationProgressReporter` writes operation progress in its own
DbContext scope. `HangfireServerOperationDispatcher` queues `ServerOperationJob`
on the `servers` queue without automatic retries; the recurring
`IServerOperationRecoveryJob` re-dispatches stuck pending work and finishes
stale running work.
