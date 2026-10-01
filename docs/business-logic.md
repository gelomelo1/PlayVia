# PlayVia Business Logic

Last updated: 2026-10-01

Status: design baseline and implementation guide. This document describes intended behavior; it does not claim that the services, authentication endpoints, agent, or workflows already exist.

## 1. Purpose and scope

PlayVia lets users select a game-server definition, choose a specific published version, provide configuration inputs, and manage a server instance on a deployment target.

The first-semester database foundation contains ASP.NET Identity and the following business entities:

| Entity | Responsibility |
| --- | --- |
| `Game` | Reference to an external game catalog entry. |
| `ServerDefinition` | General description, ownership, visibility, and lifecycle of a server offering. |
| `ServerDefinitionVersion` | A particular deployment contract, with its manifests and artifact reference. |
| `Artifact` | Metadata for an immutable package stored outside the relational database. |
| `DeploymentTarget` | A concrete execution environment assigned to a user. |
| `Agent` | Registered software responsible for executing operations on a target. |
| `ServerInstance` | A user's configured server, pinned to a definition version and target. |
| `ServerOperation` | A durable record of an asynchronous action and its outcome. |
| `Secret` | An encrypted user-owned credential or other sensitive value. |

There are no separate input, binding, or configuration-value tables in this baseline. Manifests and instance configuration are JSONB documents.

The schema prepares for Local, BYOC, and PlayVia-hosted execution. Having these enum values does not mean cloud provisioning, hosted infrastructure, payments, or community publishing are implemented in semester one.

### Decision status

The core decisions carried forward from the schema discussion are external game IDs, separate definitions and versions, exact version references, JSONB manifests, editable change notes, retained references for existing instances, and immutable package content with hash-based deduplication.

The detailed state meanings and execution policies below are the proposed implementation baseline. Numerical quotas, retry limits, heartbeat intervals, and the final manifest JSON schema remain to be defined. Section 19 lists the outstanding decisions explicitly.

## 2. Ownership, authorization, and audit

`ApplicationUser` uses ASP.NET Identity with GUID user IDs. Domain entities carry user IDs without inheriting from Identity types. Identity persistence and user management belong to Infrastructure.

| Field | Meaning |
| --- | --- |
| `OwnerUserId` | User whose resource this is; the primary ownership boundary. |
| `CreatedByUserId` | User who created the database record. |
| `UpdatedByUserId` | User who most recently modified the database record. |
| `CreatedAt` | UTC creation timestamp. |
| `UpdatedAt` | UTC timestamp of the latest update; initially null. |
| `RowVersion` | Optimistic concurrency token mapped to PostgreSQL `xmin`. |

Ownership and authorship are different. An administrator can modify another user's instance without becoming its owner. Shared entities such as games and artifacts do not have an `OwnerUserId` simply because someone created their records.

Rules:

- Derive the acting user from the authenticated server-side identity. Do not accept audit fields from a client DTO.
- Assign ownership in the application service after authorization; the generic audit code must not assign or transfer ownership.
- Preserve original creation time and creator during an update.
- Automatically stamp tracked entity changes when saving through the context. Bulk SQL and bulk EF updates need explicit equivalent handling.
- A missing HTTP identity produces a null audit user, not a fabricated user ID.
- Protect user-owned resources in every application use case. A valid foreign key alone is not authorization.
- Fetch a tracked entity and update allowed properties; avoid replacing the entire entity with a client-mapped object.
- Return a concurrency conflict instead of silently overwriting changes made by another request.

An agent authenticates as an agent, not as an arbitrary user. Do not interpret an agent identifier as an Identity user ID for audit purposes.

Background work has no original HTTP context. Preserve its human initiator in `ServerOperation.RequestedByUserId`. If a worker must attribute a particular write to that initiator, supply an explicit actor context. Otherwise its audit user is null. The operation records who requested the action; logs can separately record the executing agent.

These fields provide creation attribution and the latest modification, not a complete audit-event history.

## 3. Games

A game stores an internal ID, `ExternalProvider`, `ExternalGameId`, and `IsActive`. Names, descriptions, and images come from the external catalog; they are not authoritative duplicated columns in this baseline.

The external provider/ID pair must be unique. Catalog outages must not prevent an existing server from starting or stopping: execution depends on the pinned version, resolved manifest, and artifact, not on a fresh catalog request.

`IsActive = false` hides or disables the game for new instance creation. It does not delete definitions, invalidate pinned versions, or stop existing instances. Do not apply a global active-game query filter that hides dependencies of existing servers.

## 4. Server definitions

A definition groups related versions for one game and one server offering. It owns the general name, slug, description, publisher type, visibility, and lifecycle status.

Versions should remain variants of that offering. Once published versions exist, changing `GameId` or redefining the offering as a different server product should be rejected; create another definition instead. General presentation text can still be edited.

The slug is unique within its owner's definitions. Normalize it before saving. Referenced definitions are retained rather than cascade-deleted.

### Publisher type

| Value | Meaning |
| --- | --- |
| `Platform` | Definition maintained by authorized PlayVia administrators or a platform account. |
| `Community` | Definition maintained by its user creator. |

Users cannot grant themselves platform-publisher privileges by submitting an enum value.

### Visibility

| Value | Intended behavior |
| --- | --- |
| `Private` | Owner and authorized administrators can access and use it. |
| `Unlisted` | Not included in public browsing; accessible through its link subject to publication and access rules. |
| `Public` | Discoverable in the public catalog when published. |

Visibility is independent of status. Public draft content is not automatically published. Knowing an ID or link does not bypass authentication, ownership checks, or lifecycle checks. Sharing never grants permission to use another person's deployment target or secrets.

### Definition status

| Value | Meaning | New instances |
| --- | --- | --- |
| `Draft` | Work in progress; not an available deployment offering. | Blocked. |
| `Published` | Available offering with an eligible published version. | Allowed when other checks pass. |
| `Deprecated` | No longer recommended or offered for new servers. | Blocked. |
| `Archived` | Retired by its creator; removed from active-definition usage. | Blocked. |

Deprecating or archiving a definition does not modify or remove the runtime resources of its existing instances.

## 5. Definition versions and publishing

Each version contains a version label, editable change notes, manifest schema version, lifecycle status, user manifest, resolved manifest, artifact reference, and publication time. Version labels are unique within their definition.

| Version status | Meaning |
| --- | --- |
| `Draft` | Deployment content is being authored or validated. |
| `Published` | Deployment content is validated and frozen; eligible for new instances if the definition is also published. |
| `Deprecated` | Excluded from new instance creation; existing instances retain it. |
| `Archived` | Retired version, retained as necessary for existing references. |

Publishing must:

1. Verify the actor can publish this definition and has available quota.
2. Validate the user manifest against its declared schema version.
3. Resolve and validate runtime bindings, templates, referenced paths, and required deployment content.
4. Store or reuse a verified immutable artifact.
5. Save the resolved manifest, artifact reference, publication time, and published status together.

A version must not be published with a missing resolved manifest or missing artifact. Uploading a package alone is not publication. If external upload succeeds but publication fails, the unreferenced package is a cleanup candidate after the relevant safety period.

After publication, freeze `ServerDefinitionId`, `Version`, `ManifestSchemaVersion`, `UserManifestJson`, `ResolvedManifestJson`, `ArtifactId`, and `PublishedAt`. A published version cannot return to draft to bypass this rule. Create a new version for deployment changes.

`ChangeNotes` remain editable and do not change the artifact hash. Lifecycle status can change through authorized retirement or restoration workflows; restoring availability must re-check publication requirements and quotas.

The initial entity setters and mappings do not enforce this whole workflow automatically. Add controlled domain/service operations and appropriate database safeguards as publishing is implemented.

## 6. Manifests and configuration

| Document | Purpose | Mutability |
| --- | --- | --- |
| `UserManifestJson` | Author-facing declaration of inputs, types, defaults, validation, and UI metadata. | Editable in draft; frozen after publication. |
| `ResolvedManifestJson` | Execution contract resolving those inputs to runtime bindings and package content. | Generated/validated before publication; frozen afterward. |
| Instance `ConfigurationJson` | User-selected values for a specific server instance. | Editable through the configuration workflow. |
| Target `ConfigurationJson` | Non-secret target settings required for the execution adapter. | Controlled target updates. |
| `RuntimeMetadataJson` | Agent-reported runtime details, such as assigned ports or execution metadata. | Updated from authorized reports. |

Manifests must define which input keys are valid, their types, required/default values, bounds, and secret-reference handling. Runtime bindings may map values to environment variables, arguments, template files, or another supported execution mechanism.

The browser supplies input values. It cannot supply arbitrary resolved bindings, scripts, container instructions, or storage paths as a substitute for the published execution contract.

The application validates inputs against the instance's pinned version, rejects unsupported keys, and constructs a validated execution payload. JSONB guarantees valid JSON syntax; it does not guarantee a valid PlayVia manifest or valid business configuration.

Initially keep each input change deterministic and versioned. Apply defaults using a documented rule rather than having the browser, API, and agent each invent their own interpretation. Exact input schemas and binding kinds are outstanding design items.

Secrets are represented by references. Never persist plaintext credentials in a manifest, configuration document, operation payload, runtime metadata, or ordinary log.

## 7. Artifacts and deduplication

An artifact is an immutable deployable package. It may contain supported scripts, configuration templates, or other deployment assets. Its bytes live in external storage. PostgreSQL stores `Id`, `Sha256`, `StorageKey`, and `SizeBytes`, along with audit metadata.

The version's complete deployment contract consists of its manifests plus its artifact reference. An artifact hash identifies package bytes; it does not necessarily identify the whole version contract when manifests are stored separately.

### Upload and verification

The trusted upload/build process computes SHA-256 from the actual package bytes and records the actual size. Never trust a client-provided hash or size as verification. Validate the supported package structure and any files or paths the resolved manifest references before publishing.

Store packages using durable storage keys that do not embed an expiring signed download URL. Verify storage success before making a version available. Verify downloaded bytes against the expected hash before execution. A hash identifies content; it does not make executable content trustworthy by itself. Execution approval and isolation are separate concerns.

### Why different versions can have the same hash

Two versions can reference the same artifact when they use exactly the same stored package bytes. Their change notes or other metadata can differ. Manifests may also differ if those manifests are not embedded in the package; each version still retains its own manifest pair.

Deduplicate by verified package hash. Do not deduplicate merely by filenames, version labels, or equal-looking source files. Archive timestamps, file order, and other packaging differences can produce different bytes and hashes. Reproducible packaging can reduce unnecessary duplicates when a build pipeline is introduced.

Handle concurrent uploads of the same hash using the unique constraint and reuse the verified existing artifact. Neither successful deduplication nor knowledge of a hash grants access to a private definition or permission to execute its content.

### Immutability and retention

Do not overwrite the bytes at an existing artifact's storage key or repoint its content metadata. Changed package bytes require another artifact identity. Editing change notes requires no new artifact because change notes are outside the package content.

Retain an artifact while a retained version needs it, especially when an instance references that version. The dependency chain is `ServerInstance` -> `ServerDefinitionVersion` -> `Artifact`.

Archive and deprecation are not storage deletion. A version can be physically removed only when no instance references it and the applicable retention policy permits removal. Its artifact can be removed only when no remaining retained version references it.

Garbage collection must check both database references and external storage and be safe against concurrent publication. A simple age-based file cleanup is insufficient. Do not enable automatic artifact cleanup until reference-safe, race-safe cleanup is implemented.

`Artifact.CreatedByUserId` identifies the creator of a shared artifact record. A later user reusing identical bytes does not become its creator. That user's definition/version ownership and audit fields record their use; the artifact record is not a complete upload history.

## 8. Deployment targets and agents

### Target types

| Value | Meaning |
| --- | --- |
| `Local` | User-controlled local execution environment with an agent. |
| `Byoc` | User-provided remote infrastructure connected through an agent. |
| `PlayViaHosted` | Environment allocated and managed by PlayVia. |

The baseline models one registered agent per target. Reconnecting or upgrading an agent should normally retain that registration instead of creating duplicate target agents.

`ServerInstance.OwnerUserId` and its target's owner must match. The composite foreign key supports this invariant. A single shared target row for multiple users is therefore outside this initial ownership model; multi-tenant hosted allocation requires a later explicit design.

### Target status

| Value | Meaning |
| --- | --- |
| `Pending` | Target is registered but not yet verified/ready. |
| `Ready` | Execution requirements are satisfied and an agent can accept work. |
| `Offline` | Target cannot currently be reached or its expected agent is unavailable. |
| `Disabled` | Administratively disabled; new execution must not be dispatched. |

An agent heartbeat must not silently override an administrative disable decision.

### Agent status

| Value | Meaning |
| --- | --- |
| `Pending` | Registration or activation is incomplete. |
| `Online` | Authenticated agent with a sufficiently recent heartbeat. |
| `Offline` | No sufficiently recent heartbeat or connection is unavailable. |
| `Revoked` | Credentials have been revoked; work and reports are rejected. |

Track `LastSeenAt` and agent software version. Store a verification hash of the agent credential, not its plaintext token. Define token generation, verification, rotation, and revocation in the agent-authentication service.

An agent may execute and report only for its own assigned target and relevant operations. Validate operation IDs, instance IDs, target assignment, and configuration revisions on every report. Heartbeat and execution timeouts are configurable policies still to be selected.

Offline does not mean the game server stopped. An unreachable agent cannot prove the actual runtime state. Preserve the desired state and reconcile actual state when communication resumes.

## 9. Server instances and their two states

An instance belongs to a user, uses one target, and references an exact `ServerDefinitionVersionId`. Never resolve its deployment contract dynamically as "latest version" during start or restart.

Changing the exact version requires a future explicit upgrade workflow with validation and compatibility handling. Publishing another version does not automatically upgrade existing servers.

### Desired state

| Value | Meaning |
| --- | --- |
| `Stopped` | The user wants a retained server whose runtime is not running. |
| `Running` | The user wants the server running. |
| `Deleted` | The user wants the runtime resources removed. |

Desired state expresses intent. It is not proof of an accomplished action. The application changes it when accepting an authorized command; workers and agents attempt to satisfy it.

### Runtime state

| Value | Meaning |
| --- | --- |
| `Unknown` | No sufficiently reliable observation of the current runtime state. |
| `Provisioning` | Required runtime resources are being created. |
| `Stopped` | A provisioned runtime is confirmed not running. |
| `Starting` | Start is in progress; readiness is not yet confirmed. |
| `Running` | The defined running/readiness criterion has been confirmed. |
| `Stopping` | Stop is in progress; shutdown is not yet confirmed. |
| `Failed` | Provisioning/runtime/reconciliation failed and needs recovery or intervention. |
| `Deleting` | Runtime resources are being removed. |
| `Deleted` | Required runtime cleanup is confirmed complete. |

The service must distinguish a failed operation from a failed runtime. For example, rejected configuration changes can leave the existing server running; they should not automatically change its runtime state to `Failed`.

Define the actual readiness test for `Running` in the execution contract. A process/container existing is not necessarily equivalent to a game server ready to accept players. Until readiness probes are designed, the UI must state the limited running criterion used.

### Main transitions

| Event | Expected runtime progression | Desired state |
| --- | --- | --- |
| Create | `Unknown` -> `Provisioning` -> `Stopped` | `Stopped` for the initial create workflow. |
| Start | `Stopped` -> `Starting` -> `Running` | `Running`. |
| Stop | `Running` -> `Stopping` -> `Stopped` | `Stopped`. |
| Restart | `Running` -> `Stopping` -> `Stopped` -> `Starting` -> `Running` | Remains `Running`. |
| Delete | Current retained state -> `Deleting` -> `Deleted` | `Deleted`. |
| Execution failure | Appropriate transitional state -> `Failed`, if runtime failure is actually established | Preserve accepted intent. |
| Lost observation | Last observed state -> `Unknown` when observation becomes unreliable | Preserve accepted intent. |
| Recovery inspection | `Unknown`/`Failed` -> verified actual state | Reconcile with current intent afterward. |

These are intended progressions, not permission to blindly assign any state. An authenticated, current agent report is required to confirm observed completion. Never mark a server stopped or deleted merely because a timeout elapsed.

Examples:

- `DesiredState = Running`, `RuntimeState = Starting`: start is still in progress.
- `DesiredState = Stopped`, `RuntimeState = Running`: shutdown has been requested but not yet confirmed.
- `DesiredState = Running`, `RuntimeState = Unknown`: the system wants it running but cannot currently verify it.
- `DesiredState = Deleted`, `RuntimeState = Deleting`: cleanup is still pending.

## 10. Asynchronous operations

An API request accepts a command and persists its intent. It must not keep a database transaction or HTTP request open while waiting for a container to finish starting.

The intended flow is:

1. Authenticate and authorize the user.
2. Validate the command, current lifecycle, target readiness, and concurrency token.
3. In one database transaction, update accepted instance intent and insert a `Pending` operation with its payload and initiating user.
4. Return an accepted response containing the operation ID.
5. A dispatcher/agent claims the operation atomically and begins execution.
6. Authorized progress/results update the operation and verified runtime state.
7. The UI reads operation progress and instance state separately.

`ServerOperation` is the durable command ledger. A database insert is not evidence that work was delivered or executed. A dispatch loop, restart recovery, and agent protocol still need implementation.

### Operation types

| Value | Responsibility |
| --- | --- |
| `Create` | Provision the runtime resources for a new instance. |
| `Start` | Start a retained instance using its pinned deployment contract. |
| `Stop` | Stop its running runtime without deleting the instance. |
| `Restart` | Execute a controlled stop/start sequence. |
| `UpdateConfiguration` | Apply a particular validated configuration revision. |
| `Delete` | Stop if necessary and remove the runtime resources required by deletion policy. |

### Operation statuses

| Value | Meaning |
| --- | --- |
| `Pending` | Accepted and waiting to be claimed/executed. |
| `Running` | Claimed and executing. |
| `Succeeded` | The requested result is confirmed. |
| `Failed` | Execution failed; error details are recorded. |
| `Cancelled` | Execution was cancelled under a defined cancellation policy. |

Primary progression: `Pending` -> `Running` -> `Succeeded` or `Failed`. A pending command may be cancelled before execution. Do not label running work cancelled until the executor acknowledges cancellation or its outcome has been safely reconciled.

Set `StartedAt` when execution begins and `CompletedAt` for a terminal outcome. Keep errors in `ErrorCode` and a safe `ErrorMessage`; structured non-secret output can be stored in `ResultJson`.

### Serialization, idempotency, and recovery

- Serialize mutating execution per instance; two agents/workers must not start conflicting operations simultaneously.
- Claim work with an atomic database transition or equivalent coordination, not a separate unprotected read followed by an update.
- Scope `IdempotencyKey` to the instance. A repeated key with the same command returns the existing operation; a repeated key with different command content is a conflict.
- Use operation ID for command/result identity. `CorrelationId` links related work and logs and is not a substitute for idempotency.
- Executors must make retries safe and inspect existing resources before creating replacements. Removal of an already absent runtime can be a successful idempotent result.
- A timeout must not trigger a blind destructive retry while the original execution might still be running.
- Reject or reconcile stale/duplicate reports; an old start result must not overwrite a newer desired stop/delete intent.
- Persist enough execution information for restart recovery. Multi-worker leases, delivery acknowledgments, and retry counters may require additional fields beyond the current schema.

For semester one, begin with a serialized executor and explicit recovery policy. Do not describe the current schema alone as guaranteeing exactly-once distributed execution.

## 11. Instance creation, start, stop, and restart

### Create

Check ownership, visibility/access, game activity, definition status, version status, quota, target ownership, and target readiness. Validate submitted values against the selected version and validate access to every referenced secret.

Create an instance pinned to that version and target. Set configuration revision to 1. The initial create workflow provisions a stopped server; automatically starting it is a separate product behavior to decide or an explicitly requested subsequent start operation.

### Start

Check that the instance is retained, belongs to the actor, has intact pinned content, and can execute on its target. Do not require its game/definition/version to still be offered for new creation. Deprecated or archived content remains usable for existing instances.

Set desired state to `Running` and queue the applicable operation. If verified state already satisfies the command, return a consistent no-op/already-completed result rather than creating duplicate runtime resources.

### Stop

Set desired state to `Stopped`; preserve configuration, version reference, instance identity, and retained runtime resources. Confirm shutdown through the agent before reporting runtime state `Stopped`.

### Restart

Use the same pinned version and intended configuration revision. Serialize the stop/start sequence with other mutations. Handle intermediate failure explicitly; restart is not permission to recreate the server from whichever definition version happens to be newest.

If a stop/delete request is accepted while earlier start work is completing, preserve the newer desired state, record the actual observation, and reconcile it. Do not let an old success report reset intent.

## 12. Configuration changes

The application validates the new document against the pinned manifest and checks secret access. On acceptance, increment `ConfigurationRevision` exactly once using concurrency protection and record the required `UpdateConfiguration` operation.

The operation payload identifies the exact revision and validated settings it is applying. Agents must not fetch whichever configuration happens to be current when they eventually execute an older command.

`ConfigurationRevision` identifies the logical configuration version. `RowVersion` protects concurrent changes to the entire database row. They solve different problems.

The baseline instance document represents accepted desired configuration. Successful saving does not mean the runtime already uses it. Report applied revision and outcome through operation results/runtime metadata. Ignore stale completion reports that would claim an older revision is current.

Whether individual inputs support live updates, require restart, or require reprovisioning must be declared by the execution contract. Do not assume all settings are safely hot-reloadable. If rollback becomes a product requirement, define retained configuration snapshots/history; one current JSON document alone is not a rollback history.

## 13. Deletion and soft deletion

Deleting an instance is a workflow:

1. Authorize the request and persist desired state `Deleted` with a delete operation.
2. Serialize cleanup against other running mutations.
3. Stop/remove required runtime resources according to the selected cleanup policy.
4. Confirm runtime state `Deleted`.
5. Set `DeletedAt` and remove the instance from normal active-user lists.

If the target is offline, retain deletion intent and show pending cleanup. Do not falsely report completed deletion or remove the only record needed to finish cleanup after reconnection.

A stopped server is not a deleted server. Persistent volumes, backups, and retained game data need an explicit product retention policy. Keep records required to reconcile outstanding cleanup.

Use explicit active-list predicates rather than a global soft-delete filter that hides rows from cleanup workers. Retained deleted-instance rows still reference their definition version; artifact cleanup must honor those foreign keys until instance-history retention allows removal.

Hard deletion of definitions, versions, targets, or artifacts is blocked while retained dependent records require them. Physical account deletion and removal/anonymization of audit references need a separate retention policy.

## 14. Archiving, quotas, and creator cleanup

Avoid forcing a creator to keep a definition actively published merely because another user runs it. Archiving removes it from new-instance availability and active-definition quota while keeping required historical content.

Archiving is not deletion of dependent users' servers and does not grant the creator access to those servers. Other users' instances and configuration remain owned by those users.

Reactivation is an authorized workflow that re-checks applicable quotas and eligibility. A creator must not bypass active limits by repeatedly changing visibility or status.

Active-definition usage, retained version storage, physical artifact bytes, and active server-instance usage are different metrics. Archived content still consumes storage even if it is excluded from active-definition quota. Deduplication reduces stored bytes, but shared physical bytes do not erase logical ownership or access boundaries.

No numerical limits, pricing tiers, storage billing model, or quota tables are finalized here. Define them before quota enforcement is implemented.

## 15. Secrets

Store an encrypted payload and an encryption-key identifier. Keep actual keys outside the ordinary database rows. The encryption service must define a versioned authenticated encryption format, key management, and rotation before real credentials are stored.

Only the owner and explicitly authorized system workflows may resolve a secret. Validate secret references during both configuration acceptance and execution. A GUID inside JSON is not a foreign key and does not automatically enforce secret ownership or protect against secret deletion.

Resolve secrets only when required for authorized execution. Public DTOs return permitted metadata or references, not plaintext or encrypted payloads. Scrub credentials from logs, errors, packages, operation output, and runtime metadata.

Referenced-secret rotation and deletion require a defined policy. Explicitly check JSON references or introduce reference tracking when stronger lifecycle guarantees are needed. Do not claim the current schema already supplies relational protection for references embedded in JSON.

## 16. Layer responsibilities

| Layer | Business implementation responsibility |
| --- | --- |
| Domain | Entities, domain enums, invariants, and controlled lifecycle operations. |
| Application | Use cases, authorization, validation, DTOs, entity/DTO mapping, repository interfaces, current-user interface, and orchestration. |
| Infrastructure | EF persistence/configurations, Identity stores, artifact storage, external game catalog adapter, secret encryption, and execution integrations. |
| API | HTTP routes, authenticated request identity adapter, request/response handling, dependency composition, and error/status translation. |
| Agent/executor | Actual runtime inspection and commands, integrity checks, safe retries, and authenticated progress/results. |
| React | Input UI and state display; uses server-side authorization and validation results. |

Controllers call application services. Services use abstractions and domain behavior; repositories implement persistence. DTO mapping does not assign protected ownership, publication, audit, or runtime-state fields directly from client input.

Keep each entity's mapping in a separate `IEntityTypeConfiguration<T>`. Apply the configuration assembly once after Identity's base model. Common configuration handles shared persistence fields; request audit stamping happens during saving.

Database constraints, service checks, and agent validation complement one another. Unique/foreign keys do not implement authorization, publication validation, or distributed runtime reconciliation.

## 17. Errors and user-visible behavior

Return useful operation IDs for accepted asynchronous actions. The user should be able to distinguish waiting, executing, completed, failed, and offline/unverified states.

Use consistent API error categories for invalid input, missing/inaccessible resources, authorization failure, lifecycle/concurrency conflict, and unavailable execution environments. Avoid leaking another user's resources or credentials in error details.

Display desired state and observed state without claiming success prematurely. A published catalog version is not a deployed instance, an uploaded artifact is not a published version, and an accepted command is not a completed action.

Surface safe operation failure details and recovery options. Preserve correlation information for diagnosis while excluding secrets. The exact HTTP response contracts and UI update mechanism are to be specified with the services/controllers.

## 18. Implementation acceptance scenarios

Before considering the associated feature complete, verify its applicable scenarios:

1. Disabling a game blocks new instances but allows existing servers to start/stop.
2. Deprecating/archiving definitions or versions preserves existing pinned deployments.
3. Published deployment content cannot be overwritten, while change notes can be corrected.
4. Equal verified package bytes reuse one artifact; different bytes do not overwrite that artifact.
5. A retained version/instance prevents required package cleanup.
6. A user cannot assign an instance to another user's target or resolve another user's secret.
7. Two concurrent edits do not silently overwrite each other.
8. Repeated idempotent commands do not create duplicate runtime resources.
9. Conflicting operations do not execute simultaneously on one instance.
10. Losing the agent does not falsely mark a server stopped/deleted.
11. An old start completion does not overwrite newer stop/delete intent.
12. A delayed configuration operation cannot claim a newer revision has been applied.
13. Deleting while offline retains a recoverable cleanup request.
14. An authenticated API write stamps the correct user; a worker does not invent an HTTP identity.
15. A system restart can recover persisted pending/running work without blindly repeating side effects.
16. Shared artifact reuse does not expose private definitions or credentials.

These are acceptance criteria for implementation, not a report of already executed tests.

## 19. Outstanding decisions

Resolve these when implementing the relevant feature; do not treat them as existing functionality:

| Area | Decision still required |
| --- | --- |
| Authentication | User login/session or token scheme, agent credential protocol, and exact user/agent identity claims. |
| Manifest contract | JSON schemas, supported input types/bindings, schema evolution, and validation/resolution rules. |
| Packaging | Supported package layout, reproducible builds, execution approval, and pinned external runtime dependencies. |
| Runtime readiness | What exactly qualifies as a ready/running game server and how it is probed. |
| Delivery/recovery | Dispatch protocol, acknowledgments, retry limits, timeouts, restart handling, and future lease fields. |
| Configuration | Hot-reload/restart/reprovision rules, applied-revision reporting, and rollback/history requirements. |
| Retention | Instance/operation history, game data, backups, retired versions, race-safe artifact garbage collection, and account deletion. |
| Quotas | Active-resource counts, retained-storage accounting, numerical limits, and administrator overrides. |
| Hosting | Allocation/isolation for PlayVia-hosted servers and a model for shared hosts. |
| Secrets | Encryption envelope, key storage/rotation, reference tracking, and deletion behavior. |
| API/UI contracts | Commands, error mappings, idempotency comparison rules, cancellation, and live progress delivery. |

Update this document whenever an outstanding item is decided or an implemented behavior changes. Keep the distinction between intended behavior and completed implementation visible.
