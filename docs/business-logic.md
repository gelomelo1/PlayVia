# PlayVia Business Logic

Last updated: 2026-10-28

Status: design baseline and implementation guide, with one implemented subsystem. The server-definition-version upload and validation pipeline (manifest field-ID tokens, safe ZIP processing, content-addressed storage, Docker Compose smoke test, transactional save, and upload status reporting) is implemented in the Application and Infrastructure layers; sections 5, 6, and 7 describe its actual behavior. The rest of this document, including the agent, execution workflows, quotas, and the remaining services, is the intended design and is not claimed to exist. Where a section mixes both, the text marks what is **implemented** and what is **planned**. In particular, there is no upload HTTP endpoint or UI yet, no scheduled storage cleanup job, and only local-filesystem storage and a Docker Compose runtime exist (behind replaceable interfaces).

## 1. Purpose and scope

PlayVia lets users select a game-server definition, choose a specific published version, provide configuration inputs, and manage a server instance on a deployment target.

The first-semester database foundation contains ASP.NET Identity and the following business entities:

| Entity                        | Responsibility                                                                                                    |
| ----------------------------- | ----------------------------------------------------------------------------------------------------------------- |
| `Game`                        | Reference to an external game catalog entry.                                                                      |
| `ServerDefinition`            | General description, ownership, visibility, and lifecycle of a server offering.                                   |
| `ServerDefinitionVersion`     | A particular deployment contract: its manifests and (through file mappings) the package files it deploys.         |
| `ServerDefinitionVersionFile` | One logical file of a version: a normalized package-relative path pointing at a shared `Artifact`.                |
| `Artifact`                    | Globally shared, immutable content of one file, identified by SHA-256 and stored outside the relational database. |
| `VersionUploadOperation`      | A durable record of one version upload's stage, outcome, and safe issues; separate from `ServerOperation`.        |
| `DeploymentTarget`            | A concrete execution environment assigned to a user.                                                              |
| `Agent`                       | Registered software responsible for executing operations on a target.                                             |
| `ServerInstance`              | A user's configured server, pinned to a definition version and target.                                            |
| `ServerOperation`             | A durable record of an asynchronous action and its outcome.                                                       |
| `Secret`                      | An encrypted user-owned credential or other sensitive value.                                                      |

There are no separate input, token-binding, or configuration-value tables in this baseline. Manifests and instance configuration are JSONB documents. The upload pipeline's `ServerDefinitionVersionFile` and `VersionUploadOperation` tables were added by the `AddVersionUploadPipeline` migration, which also removed `ServerDefinitionVersion.ArtifactId`.

The schema prepares for Local, BYOC, and PlayVia-hosted execution. Having these enum values does not mean cloud provisioning, hosted infrastructure, payments, or community publishing are implemented in semester one.

### Decision status

The core decisions carried forward from the schema discussion are external game IDs, separate definitions and versions, exact version references, JSONB manifests, editable change notes, retained references for existing instances, and immutable content with hash-based deduplication. The upload pipeline has since decided and implemented: the manifest `fields` schema and the `{{playvia.identifier}}` token syntax (section 6), per-file global content deduplication by SHA-256 with per-version file mappings, the default upload limits (section 7), and the transactional model between blob storage and the database.

The detailed state meanings and execution policies for instances, targets, agents, and operations below are the proposed implementation baseline. Per-user quotas, retry limits, and heartbeat intervals remain to be defined. Section 19 lists the outstanding decisions explicitly.

## 2. Ownership, authorization, and audit

`ApplicationUser` uses ASP.NET Identity with GUID user IDs. Domain entities carry user IDs without inheriting from Identity types. Identity persistence and user management belong to Infrastructure.

| Field             | Meaning                                                      |
| ----------------- | ------------------------------------------------------------ |
| `OwnerUserId`     | User whose resource this is; the primary ownership boundary. |
| `CreatedByUserId` | User who created the database record.                        |
| `UpdatedByUserId` | User who most recently modified the database record.         |
| `CreatedAt`       | UTC creation timestamp.                                      |
| `UpdatedAt`       | UTC timestamp of the latest update; initially null.          |
| `RowVersion`      | Optimistic concurrency token mapped to PostgreSQL `xmin`.    |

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

The external provider/ID pair must be unique. Catalog outages must not prevent an existing server from starting or stopping: execution depends on the pinned version, resolved manifest, and file contents, not on a fresh catalog request.

`IsActive = false` hides or disables the game for new instance creation. It does not delete definitions, invalidate pinned versions, or stop existing instances. Do not apply a global active-game query filter that hides dependencies of existing servers.

## 4. Server definitions

A definition groups related versions for one game and one server offering. It owns the general name, slug, description, publisher type, visibility, and lifecycle status.

Versions should remain variants of that offering. Once published versions exist, changing `GameId` or redefining the offering as a different server product should be rejected; create another definition instead. General presentation text can still be edited.

The slug is unique within its owner's definitions. Normalize it before saving. Referenced definitions are retained rather than cascade-deleted.

### Publisher type

| Value       | Meaning                                                                           |
| ----------- | --------------------------------------------------------------------------------- |
| `Platform`  | Definition maintained by authorized PlayVia administrators or a platform account. |
| `Community` | Definition maintained by its user creator.                                        |

Users cannot grant themselves platform-publisher privileges by submitting an enum value.

### Visibility

| Value      | Intended behavior                                                                                     |
| ---------- | ----------------------------------------------------------------------------------------------------- |
| `Private`  | Owner and authorized administrators can access and use it.                                            |
| `Unlisted` | Not included in public browsing; accessible through its link subject to publication and access rules. |
| `Public`   | Discoverable in the public catalog when published.                                                    |

Visibility is independent of status. Public draft content is not automatically published. Knowing an ID or link does not bypass authentication, ownership checks, or lifecycle checks. Sharing never grants permission to use another person's deployment target or secrets.

### Definition status

| Value        | Meaning                                                       | New instances                   |
| ------------ | ------------------------------------------------------------- | ------------------------------- |
| `Draft`      | Work in progress; not an available deployment offering.       | Blocked.                        |
| `Published`  | Available offering with an eligible published version.        | Allowed when other checks pass. |
| `Deprecated` | No longer recommended or offered for new servers.             | Blocked.                        |
| `Archived`   | Retired by its creator; removed from active-definition usage. | Blocked.                        |

Deprecating or archiving a definition does not modify or remove the runtime resources of its existing instances.

## 5. Definition versions and publishing

Each version contains a version label, editable change notes, tags, manifest schema version, lifecycle status, user manifest, resolved manifest, a set of file mappings (`ServerDefinitionVersionFile`: normalized package-relative path -> shared `Artifact` content), and publication time. Version labels are unique within their definition. There is no single package artifact reference on a version.

| Version status | Meaning                                                                                                     |
| -------------- | ----------------------------------------------------------------------------------------------------------- |
| `Draft`        | Deployment content is being authored or validated.                                                          |
| `Published`    | Deployment content is validated and frozen; eligible for new instances if the definition is also published. |
| `Deprecated`   | Excluded from new instance creation; existing instances retain it.                                          |
| `Archived`     | Retired version, retained as necessary for existing references.                                             |

Publishing must:

1. Verify the actor can publish this definition and has available quota.
2. Validate the user manifest against its declared schema version.
3. Resolve and validate runtime tokens, templates, referenced paths, and required deployment content.
4. Smoke-test the rendered package, then store or reuse verified immutable file content.
5. Save the user manifest, resolved manifest, file mappings, publication time, and published status together.

A version must not be published with a missing resolved manifest or missing file content. Uploading a package alone is not publication. If external storage succeeds but the database save fails, the unreferenced blobs are removed by compensation or reclaimed later (section 7).

**Implemented:** the version upload pipeline (section 7) performs steps 2-5 for a single upload request and saves the version in one database transaction. The request's `PublishOnSuccess` flag decides the saved status: `true` saves the version as `Published` with `PublishedAt` set (and a newly created definition as `Published`), `false` saves a `Draft`. Nothing is saved when any pipeline stage fails, so a version is never published with a missing resolved manifest or missing files. **Planned:** the separate publish/restore workflow for existing drafts, per-user quota checks (step 1), and authorization beyond "the uploader owns the target definition". The upload target must be a definition owned by the uploading user; another owner's definition is reported exactly like a missing one.

After publication, freeze `ServerDefinitionId`, `Version`, `ManifestSchemaVersion`, `UserManifestJson`, `ResolvedManifestJson`, the version's file mappings (`ServerDefinitionVersionFile` rows and the content they reference), and `PublishedAt`. A published version cannot return to draft to bypass this rule. Create a new version for deployment changes.

`ChangeNotes` remain editable and do not change any file's hash. Lifecycle status can change through authorized retirement or restoration workflows; restoring availability must re-check publication requirements and quotas.

The entity setters and mappings do not enforce the whole freezing workflow automatically. Add controlled domain/service operations and appropriate database safeguards as the publish and edit workflows are implemented.

## 6. Manifests and configuration

| Document                     | Purpose                                                                                                                                         | Mutability                                                  |
| ---------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------- |
| `UserManifestJson`           | Author-facing declaration of inputs, types, defaults, validation, and UI metadata.                                                              | Editable in draft; frozen after publication.                |
| `ResolvedManifestJson`       | Execution contract: which package files contain tokens for which fields, generated from the validated manifest and the actual archive contents. | Generated by the upload pipeline; frozen after publication. |
| Instance `ConfigurationJson` | User-selected values for a specific server instance.                                                                                            | Editable through the configuration workflow.                |
| Target `ConfigurationJson`   | Non-secret target settings required for the execution adapter.                                                                                  | Controlled target updates.                                  |
| `RuntimeMetadataJson`        | Agent-reported runtime details, such as assigned ports or execution metadata.                                                                   | Updated from authorized reports.                            |

Manifests must define which input keys are valid, their types, required/default values, bounds, and secret-reference handling. **Implemented:** the only runtime value-substitution mechanism is a PlayVia file token inside a text file of the package (see "PlayVia file tokens" below). Other mechanisms, such as arguments or per-instance environment-variable injection, are not implemented and would need an explicit manifest design.

The browser supplies input values. It cannot supply arbitrary resolved token maps, scripts, container instructions, or storage paths as a substitute for the published execution contract.

For the current Create Server configuration UI, `UserManifestJson` is a JSON
object with a `fields` array. Each field requires a unique non-empty `id`,
`label`, `section`, a supported `type`, and a correctly typed `default`.
Supported UI types are `text`, `number`, `checkbox`, `select`, `radio`,
`slider`, `textarea`, `multi-select`, `autocomplete`, and `multi-autocomplete`.
`select`, `radio`, and `autocomplete` values are one option value;
`multi-select` and `multi-autocomplete` values are arrays of option values.
These types require a non-empty `options` array of
`{ "label": string, "value": string | number }` objects, with unique values;
each required choice default must be present in the options. Optional select,
radio, and autocomplete fields may use an empty-string default to start
unselected; each field may set `required` to `false`, and it defaults to `true`. Required text,
textarea, and number fields need a non-empty value; select/autocomplete fields
need a valid selection and multi-choice fields need at least one. Boolean fields
are satisfied by either `true` or `false`. Optional fields may be empty or
unselected, in which case regex, numeric range, and option-membership checks are
skipped. `requiredErrorMessage` optionally customizes missing-value errors.
Numeric fields may declare `min`, `max`, and positive `step` constraints.
`minErrorMessage` and `maxErrorMessage` optionally provide user-facing range
errors. Text and textarea fields may declare a compilable `regex` pattern and
optional `regexErrorMessage`. The backend compiles and evaluates patterns with a bounded
match timeout. `placeholder` and `hint` are optional strings. A malformed or
missing manifest yields no configuration fields and an explicit unavailable
warning; the API does not fabricate defaults or inputs. The Create Server
mapping and the upload pipeline use the same parser (`UserManifestParser`), so
one rule set defines a valid manifest.

Example (the optional `schemaVersion` is described below):

```json
{
  "schemaVersion": 1,
  "fields": [
    {
      "id": "max-players",
      "label": "Maximum players",
      "type": "slider",
      "default": 20,
      "section": "Gameplay",
      "min": 1,
      "max": 100,
      "step": 1,
      "hint": "Maximum simultaneous players"
    }
  ]
}
```

The wizard validates every field against the selected version's parsed manifest and blocks progression while any field is invalid; the upload pipeline applies the same required, regex, range, and option rules to submitted smoke-test values and rejects invalid configurations. A persisted server-instance configuration endpoint and execution payload are planned. JSONB guarantees valid JSON syntax; it does not guarantee a valid PlayVia manifest or valid business configuration.

Initially keep each input change deterministic and versioned. Apply defaults using a documented rule rather than having the browser, API, and agent each invent their own interpretation. The token rules below define how a field's value reaches package files; they are validated at upload time and exercised with test values during the smoke test. Applying a real user's configuration to a deployed server instance is **planned** and is not implemented.

### Manifest schema (version 1)

| Property        | Required | Meaning                                                                                                        |
| --------------- | -------- | -------------------------------------------------------------------------------------------------------------- |
| `fields`        | Yes      | The UI schema described above, unchanged. At most 200 fields (`MaxManifestFields`).                            |
| `schemaVersion` | No       | Only `1` is accepted; any other value is an error. When omitted, version 1 is assumed.                         |
The manifest accepts only `fields` and optional `schemaVersion`; a `bindings` property (or any other unknown manifest property) is rejected. Field IDs must be a letter followed by letters, digits, `_`, or `-`, so every valid field ID can be used in the token grammar. The complete `playvia.<fieldId>` identifier is limited to 100 characters. Duplicate field IDs are rejected. The manifest itself may not exceed 1 MiB. `requiredErrorMessage`, `regexErrorMessage`, `minErrorMessage`, and `maxErrorMessage` are optional; when supplied, the violated rule surfaces that message. Regex matching uses a 100 ms backend timeout.

### PlayVia file tokens

PlayVia substitutes declared input values into text files of a package using the token `{{playvia.identifier}}`. For example, a Compose file may contain `SERVER_NAME: "{{playvia.server-name}}"`. The `playvia.` namespace distinguishes PlayVia tokens from Docker Compose `${VARIABLE}` interpolation, but `{{...}}` is also used by some template engines, so it is a PlayVia convention and not a universally collision-free syntax. The single authoritative grammar is `PlayViaTokenSyntax` in the Application layer.

Grammar and matching:

- `token = "{{" identifier "}}"` and `identifier = "playvia." name`, where `name` is one ASCII letter followed by ASCII letters, digits, `_`, or `-`. An identifier is at most 100 characters.
- Matching is case-sensitive, allows no whitespace anywhere in the token, and does not support nested braces.
- Tokens are implicitly bound by field ID: `{{playvia.max-players}}` uses the field whose ID is `max-players`. Tokens are never discovered from environment variables.
- An unescaped, well-formed token whose field ID is not declared is a validation error. The message tells the author to declare a field with that ID or escape the token as `\{{playvia.name}}` if it is literal text.
- A malformed PlayVia-shaped token is a validation error, not a silent literal: wrong letter case (`{{PlayVia.x}}`), whitespace after `{{`, an invalid identifier, or a missing closing `}}`.
- Fields need not be used as tokens in any package file. An unused field remains valid and has no discovered token occurrences.
- A package file that contains token syntax (valid or malformed) must be UTF-8 text without NUL bytes. Token syntax in a non-UTF-8 or NUL-containing (binary) file is a validation error because it cannot be rendered safely. Binary files without token syntax are accepted and are never modified.

Escaping:

- Exactly one backslash immediately before `{{playvia.` makes the token literal text. During rendering the single backslash is removed and the literal `{{playvia.x}}` stays, so `\{{playvia.x}}` renders as `{{playvia.x}}`.
- Only that one backslash is consumed; other backslashes are untouched. `\\{{playvia.x}}` therefore renders as `\{{playvia.x}}` and is still literal (the backslash directly before the braces is the escape character).
- **Limitation:** a real token that is directly preceded by a literal backslash cannot be expressed, because that backslash is always read as an escape. Separate them with other text if a backslash must precede a substituted value.

Rendering and substitution values:

- The scanner and renderer are plain-text, byte-aware routines, not a template engine. They evaluate nothing, perform no recursion, and never re-expand a substituted value. Substituted values are inserted literally.
- Environment variables are not a PlayVia token target, and PlayVia does not discover environment-variable tokens (for example `MAX_PLAYERS` or `${VAR}`). Docker Compose `${VAR}` interpolation remains a Docker concern. During validation and the smoke test it is evaluated with a scrubbed environment (section 7), and a package that needs a value from PlayVia must use a field-ID token instead.
- Values are inserted without destination-format escaping. Text values reject control characters (`textarea` additionally permits line breaks and tabs) and may have at most 4096 characters (`MaxTokenValueLength`). Escaping a user-supplied value for its destination format (for example YAML or a properties file) when a real instance is deployed is **planned** and still an open decision.

### Resolved manifest

`ResolvedManifestJson` is generated by the upload pipeline from the validated manifest and the actual archive contents. It is never accepted from the client. It records the discovered token occurrences for each field and contains no smoke-test values, secrets, absolute paths, or hashes. JSON uses camelCase property names:

```json
{
  "schemaVersion": 1,
  "composeFile": "docker-compose.yml",
  "tokenSyntax": "{{playvia.<name>}}",
  "escapeSyntax": "\\{{playvia.<name>}}",
  "fields": [
    {
      "id": "max-players",
      "fieldType": "slider",
      "files": [
        {
          "path": "docker-compose.yml",
          "occurrences": [{ "line": 13, "column": 21 }]
        }
      ]
    }
  ],
  "templateFiles": ["docker-compose.yml"]
}
```

Paths are package-relative, normalized, `/`-separated, NFC, and contain no `.` or `..` segments. Fields follow the manifest's order, including fields with no token occurrences; files are sorted by path and occurrences by position. `line` and `column` are 1-based (columns count UTF-8 characters). `templateFiles` is the sorted set of files that contain at least one token occurrence. Escaped (literal) tokens are not recorded.

Secrets are represented by references. Never persist plaintext credentials in a manifest, configuration document, operation payload, runtime metadata, or ordinary log.

## 7. Artifacts, storage, and the version upload pipeline

PlayVia stores deployable content as individual files. Each distinct file content is one globally shared, immutable `Artifact`; each version lists its files as `ServerDefinitionVersionFile` mappings (normalized package-relative path -> `Artifact`). An uploaded ZIP is an input that is inspected and unpacked; the ZIP itself is not stored as the canonical artifact.

**Implemented:** the `IVersionUploadPipeline` Application service orchestrates the upload end to end, with local-filesystem blob storage, a Docker Compose container runtime, PostgreSQL persistence, and database-backed status reporting, each behind an Application-owned interface. **Not implemented yet:** an HTTP endpoint or UI for uploading, a scheduled storage cleanup job, per-user quotas, object-storage or non-Docker runtime implementations, and production wiring of the storage and Docker settings. Today the pipeline is called only from code (the development seeder and tests).

### Artifact and version-file model

| Entity                        | Content                                                                                                                                     |
| ----------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- |
| `Artifact`                    | `Sha256` (unique), `StorageKey` (unique), `SizeBytes`, and audit fields. It has no owner, path, or visibility; it is only content identity. |
| `ServerDefinitionVersionFile` | The version, the normalized `Path` (unique per version), and the `Artifact`. This is the logical, per-version file layout.                  |

The version's complete deployment contract consists of its manifests plus its file mappings. `ServerDefinitionVersion.ArtifactId` no longer exists; the `AddVersionUploadPipeline` migration removed it. An artifact hash identifies the bytes of one file, not a whole package or version.

Authorization stays on the definition and version. Never authorize access merely because a caller knows a hash, artifact ID, or storage key. The upload target check returns the same "not found" result for another user's definition as for a missing one, and errors never mention other users' content or whether a hash already exists.

### Upload pipeline

The caller supplies a `VersionUploadRequest`: the owner, an existing definition ID or the data of a new definition, version label, change notes, tags, `PublishOnSuccess`, the user manifest JSON, a readable and seekable archive stream, and the smoke-test configuration (field values plus a readiness probe). The caller owns and disposes the archive stream; the pipeline only reads it. Expected failures return an unsuccessful `VersionUploadResult` with safe issues; cancellation is rethrown after cleanup.

Stages run in order. Each stage records a stable stage code, and the pipeline fails fast: the first failing stage stops the upload, nothing is saved, and cleanup runs.

| Stage code                 | What happens                                                                                                                                                                                                                                                                                     |
| -------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `upload_received`          | The status record is created (before any validation).                                                                                                                                                                                                                                            |
| `validating_request`       | Cheap checks of the request (owner, target choice, version label, notes, manifest size, archive size, smoke-test shape and probe), then target resolution (ownership, game, slug, version uniqueness).                                                                                           |
| `validating_manifest`      | The user manifest is parsed and validated (section 6).                                                                                                                                                                                                                                           |
| `inspecting_archive`       | Archive metadata inspection without extraction, the per-definition logical quota check, then streamed extraction into a disposable workspace.                                                                                                                                                    |
| `validating_tokens`        | Every extracted file is scanned for tokens; occurrences are matched to field IDs; the resolved manifest is built from the actual contents.                                                                                                                                    |
| `validating_features`      | The optional adapter configuration and its declared features are verified against the registry and the Compose source (see [adapters-and-server-management.md](adapters-and-server-management.md)). |
| `preparing_smoke_test`     | Smoke-test values are validated and a rendered test copy of the package is written to a separate workspace and verified.                                                                                                                                                                         |
| `starting_test_deployment` | The rendered package is validated against the container security policy and started as an isolated Compose project.                                                                                                                                                                              |
| `checking_readiness`       | The readiness probe is evaluated until it succeeds, fails, or times out; the deployment is always removed afterwards.                                                                                                                                                                            |
| `processing_artifacts`     | File hashes are computed, existing content is verified and reused, and new content is staged, verified, and atomically published.                                                                                                                                                                |
| `saving_version`           | One database transaction saves the definition (if new), version, missing artifacts, and file mappings.                                                                                                                                                                                           |
| `completed`                | Terminal success. Housekeeping failures after the commit are logged and never turn a committed upload into a failure.                                                                                                                                                                            |
| `failed`                   | The status message of a failed operation. The recorded stage code is the stage during which the failure happened, including the smoke-test stages `starting_test_deployment` and `checking_readiness`. |

The pipeline reports these errors by stable error code, including `request_invalid`, `target_invalid`, `manifest_invalid`, `adapter_configuration_invalid`, `archive_invalid`, `definition_quota_exceeded`, `tokens_invalid`, `smoke_test_configuration_invalid`, `render_failed`, `container_runtime_unavailable`, `compose_policy_violation`, `smoke_test_start_failed`, `smoke_test_not_ready`, `blob_integrity_failed`, `version_exists`, `slug_taken`, `upload_cancelled`, and `upload_internal_error`. Individual problems are returned as issues with a code, a safe message, and optionally a package path, property, token ID, line, and column. Issues, messages, and errors never contain configuration values, secrets, absolute host paths, raw container output, or stack traces.

### Safe ZIP processing

Processing is two-pass. Inspection reads only archive metadata and applies every check before any file is extracted. Extraction then streams one entry at a time into a disposable workspace and counts the bytes actually expanded, never trusting declared sizes.

Rejected during inspection or extraction:

- Absolute paths, drive letters, `:` and control characters, `.` or `..` segments, empty segments, segments ending in a space or `.`, and overlong paths (400 characters) or segments (255 characters). Backslashes in names are treated as separators and normalized to `/` (so `a\b` is `a/b`); a name that then duplicates another entry is rejected. Every path is normalized to NFC with `/` separators.
- Duplicate paths, and different paths that collide after case or Unicode-normalization folding.
- A path that is both a file and a directory.
- Symbolic links, special files, and Windows reparse points.
- Malformed archives, and entries that are encrypted, corrupt, or use an unsupported compression method. Entries whose real size differs from the declared size are also rejected.
- A package without a root-level `docker-compose.yml`. Empty directory entries are ignored; only files are stored.

Default limits (`PackageLimits`, configurable under `VersionUpload:Limits`; configuration is validated when the application starts):

| Limit                            | Default | Setting                     |
| -------------------------------- | ------- | --------------------------- |
| User manifest                    | 1 MiB   | `MaxManifestBytes`          |
| Uploaded archive                 | 25 MiB  | `MaxArchiveBytes`           |
| One file, expanded               | 10 MiB  | `MaxFileBytes`              |
| Total expanded package           | 25 MiB  | `MaxTotalUncompressedBytes` |
| Logical bytes of a definition    | 100 MiB | `MaxDefinitionLogicalBytes` |
| Entries in the archive           | 1000    | `MaxEntryCount`             |
| Directory depth (path segments)  | 16      | `MaxDirectoryDepth`         |
| Compression ratio                | 100     | `MaxCompressionRatio`       |
| Ratio check applies from         | 64 KiB  | `CompressionRatioMinBytes`  |
| Manifest fields                  | 200     | `MaxManifestFields`         |
| Characters in a text token value | 4096    | `MaxTokenValueLength`       |

The compression-ratio limit applies to each entry of at least 64 KiB expanded and to the whole archive. The 100 MiB per-definition limit adds the new package's expanded bytes to the logical bytes of all existing file mappings of that definition across versions. It counts logical bytes: shared content is counted once per mapping and is not deduplicated for this limit. These numbers are defaults for the upload pipeline, not a final product quota; per-user quotas remain undecided (sections 14 and 19).

### Smoke test

Every upload is smoke-tested before anything is stored. **Implemented:** a Docker Compose runtime; other runtimes are **planned**.

- **Test configuration.** The request supplies test values keyed by manifest field ID; omitted fields use their manifest defaults, and unknown keys are rejected. Values are validated against the same type, `regex`, `min`, `max`, `step`, and `options` rules as wizard input, and text values reject control characters. These values are test-only: they are never persisted and never appear in the resolved manifest, status, or issues.
- **Rendering.** The pipeline renders a copy of the package into a separate disposable workspace. The extracted source files are never modified. After rendering it re-scans the output and fails if an unresolved, unescaped token remains or if any discovered token was not replaced everywhere it was found. Escaped literals and inserted values are excluded from that re-scan, so a substituted value is never expanded again.
- **Readiness probe.** The probe is supplied by the request and is never hardcoded per game. `ComposeHealthCheck` requires the named service's declared Compose or image health check to become healthy; a service without any health check is reported as "could not be verified" and fails the smoke test rather than counting as success. `Tcp` and `Http` probes connect to the probed container port, which PlayVia publishes on a loopback ephemeral port, through `ContainerRuntime:ProbeHost` (default `127.0.0.1`); an `Http` probe also checks the path and expected status. A service that exits or dies fails immediately.
- **Timeouts.** The probe's readiness timeout defaults to 5 minutes and is capped at 15 minutes (`VersionUpload:SmokeTest:DefaultReadinessTimeout` and `MaxReadinessTimeout`). Starting the deployment times out after `ContainerRuntime:StartTimeout` (10 minutes), and other Docker commands after `CommandTimeout` (2 minutes).
- **Cleanup.** The deployment is always removed, including after failure or cancellation. If removal fails after a failed smoke test, a `cleanup_failed` issue is added to the failure; if it fails after a successful one, the error is logged for an operator and the upload continues.

### Container security policy

`ComposeSourceInspector`, `ComposeSecurityPolicy`, and `DockerComposeRuntime` treat the package's Compose file as untrusted input.

1. The raw YAML is inspected first because `docker compose config` resolves `include` and `extends` before any policy could see them: `include`, `extends`, and `env_file` are rejected anywhere in the file.
2. The effective configuration is produced by `docker compose config` with an argument list (never a shell string), a scrubbed environment, `HOME` pointed at the workspace's control folder, and an empty env-file. Compose `${VAR}` interpolation is therefore evaluated without PlayVia's own configuration, and the policy validates the values Docker would really use. Each operation also gets its own Docker client configuration (`DOCKER_CONFIG` inside the control folder) that reuses the host's plugins and contexts but drops registry credentials and credential helpers, so uploaded packages can only pull public images.
3. `ComposeSecurityPolicy` validates that configuration and writes a hardened JSON copy that is the file actually started.

Rejected, among other host-affecting keys: privileged mode; `pid`, `ipc`, `uts`, `userns_mode`, `cgroup`, and `network_mode`; devices and GPUs; `cap_add` beyond Docker's default capability set; `security_opt`; `sysctls`; `build` (a prebuilt `image` is required); `env_file`, `extends`, and `include`; a fixed `container_name`; `volumes_from`; external networks and volumes; volume or network drivers other than `local`/`bridge` and any `driver_opts`; secrets, configs, and models; the Docker socket and `use_api_socket`; `host-gateway` mappings; and every bind mount whose source is outside the rendered package (bind mounts of the package itself are made read-only; named volumes and tmpfs are allowed).

Enforced in the hardened copy: published ports are rewritten to `127.0.0.1` with an ephemeral host port (the probed container port is published even if the package did not declare it); `restart: "no"`; `no-new-privileges`; memory, swap, CPU, and PID limits (defaults 2 GiB, 2 CPUs, 512 PIDs, from `ContainerRuntime`); bounded `json-file` logging (1 MB, 2 files); and `com.playvia.managed`, `com.playvia.purpose`, and `com.playvia.operation` labels. The project name is unique per deployment: `playvia-<purpose>-<operationId>`.

Network and lifecycle:

- Outbound network access from test containers is **allowed by default**. This is a deliberate, documented decision because game images commonly download server files at startup. Setting `ContainerRuntime:AllowOutboundNetwork=false` makes every project network `internal`.
- Cleanup always runs `docker compose down --volumes --remove-orphans` for that one project, also after failure or cancellation. There is no global prune.
- Raw container logs and Docker diagnostics are collected only for server-side logging, sanitized (package paths replaced, secret-like values redacted) and truncated. User-visible errors carry only PlayVia's fixed messages, at most one sanitized, truncated line of Docker's own error text, and the policy issues above.
- If Docker or Docker Compose is missing or unreachable the upload fails with the explicit `container_runtime_unavailable` error. The smoke test is never silently skipped.

Known limitations:

- With a Docker-outside-of-Docker dev container, bind mounts of the rendered package require the workspace directory to be visible to the Docker daemon at the same path; named volumes work everywhere. The default workspace directory in the dev container is inside a named volume, which the host daemon does not see at that path, so a package that bind-mounts its own files generally does not work there without path mapping (an open decision).
- Loopback `Tcp` and `Http` probes require that the PlayVia process shares the loopback network of the Docker daemon's host. Otherwise use `ComposeHealthCheck` or set `ContainerRuntime:ProbeHost`.

### Content storage

`IArtifactBlobStore` addresses individual file contents by SHA-256. Callers never see or assume a filesystem path, so an object-storage implementation can replace the local one. The SHA-256 is always computed on the server over the actual uncompressed bytes; a client-provided hash or size is never trusted.

The local implementation (`LocalFileSystemBlobStore`) uses this layout under `Storage:ArtifactStorageDirectory`:

```text
<ArtifactStorageDirectory>/sha256/<first-2-hex>/<sha256>     published, immutable blobs
<ArtifactStorageDirectory>/.staging/<operationId>/<id>.part  in-flight, unpublished content
```

Staging is on the same filesystem, so publication is an atomic rename and a partial file is never at a blob path. Staging copies the stream while hashing and rejects content that is larger than expected or does not match the expected hash and size. On Unix, staged and published blobs are made read-only. The storage key does not embed any expiring signed URL.

Deduplication is global: identical bytes are stored once regardless of path, version, definition, or uploading user, and each version keeps its own file mapping. An existing blob is verified (size and a full re-hash) before it is reused, and it is also compared with any existing `Artifact` row for the same hash. Sharing physical bytes never shares ownership, visibility, credentials, or authorization. ZIPs with different timestamps or entry order but identical files therefore reuse the same file contents.

### Consistency, failure, and cleanup

Blob files and database rows cannot share one transaction, so the pipeline orders its work to make every failure recoverable: validate -> smoke test -> hash -> stage -> verify -> atomically publish blobs -> **one** database transaction (a single `SaveChanges` creating the definition if new, the version, missing artifacts, and all file mappings) -> complete. Unreferenced blobs are harmless because they are immutable and content-addressed.

- An in-process claim registry plus a publication gate protect blobs that concurrent operations in the same process want. Compensation after a failure deletes only blobs that this operation created, that no database row references, and that no other in-process operation has claimed.
- `CleanupAbandonedAsync(minimumAge, ...)` reclaims stale staging folders and unreferenced blobs older than the minimum age. It is the recovery path for crashes and for other processes. **It is not scheduled or wired yet**; do not enable automatic cleanup without a grace period, because a blob may be published a moment before its database transaction commits.
- If two uploads create the same artifact hash concurrently, the unique-index conflict is retried (up to three attempts) and reuses the winner's row. A concurrent duplicate version label returns `version_exists`, and a duplicate slug `slug_taken`.
- A failed cleanup never replaces the primary error; it is logged and added as a separate `cleanup_failed` issue. Cancellation triggers cleanup and is then rethrown.
- Deleting a version later must not delete shared content that another version still references; see "Immutability and retention".

### Upload status

`VersionUploadOperation` records each upload and is separate from `ServerOperation`, which tracks server-instance work. It stores the owner, the requested version, the status (`Running`, `Succeeded`, `Failed`, `Cancelled`), the current stage and its stable stage code, a safe status message, an error code and message, up to 50 issues as JSON, and start and completion times. The resulting definition and version IDs are set on success.

`IUploadProgressReporter` is the write side and `IVersionUploadStatusReader` the read side, both implemented by `DatabaseUploadProgressReporter`. It uses its own DbContext scope for every call, so a failed or cleared pipeline transaction can never roll back or accidentally save status updates. The status reader returns a record only to its owner. An HTTP status endpoint and UI are **planned**.

### Development sample data

`DevelopmentSampleDataSeeder` creates the sample game and definition directly, but creates the sample version **only** through `IVersionUploadPipeline`: the same stages, a real Docker smoke test, and real storage, with no shortcut. It loads `playvia-minecraft-server.zip` from `Storage__UploadSourceDirectory` first and otherwise from the repository fixture `src/PlayVia/PlayVia.Infrastructure/Assets/playvia-minecraft-server.zip`, which is copied to the build output. The fixture contains a root-level `docker-compose.yml` that uses `{{playvia.server-name}}`, `{{playvia.max-players}}`, `{{playvia.difficulty}}`, `{{playvia.gamemode}}` and `{{playvia.hardcore}}` (the itzg `SERVER_NAME`, `MAX_PLAYERS`, `DIFFICULTY`, `MODE` and `HARDCORE` variables). Every manifest field is rendered into the Compose file of every sample package: text with a server-name regex and custom message, number with custom minimum/maximum messages, two selects (difficulty, game mode) and a hardcore checkbox. Hardcore is a separate checkbox because it is not a game mode: the image takes it as its own `HARDCORE` variable. The Fabric (`playvia-minecraft-fabric-server.zip`) and Paper (`playvia-minecraft-paper-server.zip`) samples are seeded the same way; each version declares only the adapter features its runtime really supports (see [adapters-and-server-management.md](adapters-and-server-management.md), section 16).

The seeder is idempotent: it skips a sample version that already has file mappings and replaces a legacy version without files. It throws an actionable error when the ZIP is missing or the pipeline fails. It runs only in Development: the API calls it during `--migrate` when `IsDevelopment()`, and `--reseed-dev-data` (which deletes the sample definition and everything created from it — servers of its versions with their containers, volumes, workspaces and rows, drafts, upload operations, versions, unreferenced artifacts and blobs — and recreates it through the pipeline) is rejected outside Development. Seeding needs Docker and internet access because the smoke test pulls and starts the game image.

### Configuration reference

| Setting (environment name)                                                  | Meaning                                                                                                                                                                                                                                                            |
| --------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `Storage__UploadSourceDirectory`                                            | Directory of incoming ZIPs (used by the sample seeder).                                                                                                                                                                                                            |
| `Storage__ArtifactStorageDirectory`                                         | Root of the content-addressed blob store.                                                                                                                                                                                                                          |
| `Storage__WorkspaceDirectory`                                               | Parent of disposable per-operation workspaces.                                                                                                                                                                                                                     |
| `VersionUpload__Limits__*`                                                  | The `PackageLimits` above.                                                                                                                                                                                                                                         |
| `VersionUpload__SmokeTest__DefaultReadinessTimeout` / `MaxReadinessTimeout` | Probe timeout default and cap.                                                                                                                                                                                                                                     |
| `ContainerRuntime__*`                                                       | `DockerExecutable` (`docker`), `StartTimeout` (10 min), `CommandTimeout` (2 min), `ProbeInterval` (2 s), `MemoryLimitBytes` (2 GiB), `CpuLimit` (2), `PidsLimit` (512), `StopGracePeriodSeconds` (10), `AllowOutboundNetwork` (`true`), `ProbeHost` (`127.0.0.1`). |

The three storage directories must be absolute, separate (not equal and not nested), and valid inside the PlayVia process. They and the container settings are validated lazily on first use, so environments that never upload start without them; the limits and smoke-test policy are validated at startup.

In the dev container these are set in `src/infrastructure/compose/.env.dev` (template: `.env.dev.example`) to `incoming/`, `artifacts/`, and `workspaces/` folders under `/var/lib/playvia`, a bind mount of the host folder `PLAYVIA_STORAGE_HOST_DIR` (set in `.env.dev`, applied by `compose.storage.yml`). Rebuild the dev container after changing compose or env files. Production wiring of the storage and Docker settings is a later step.

### Upload and verification principles

The trusted server-side pipeline computes the SHA-256 and size from the actual bytes. Never trust a client-provided hash or size as verification. Verify stored bytes against the expected hash before reuse and before execution. A hash identifies content; it does not make executable content trustworthy by itself. The smoke test and container security policy above are the first isolation layer; execution approval and isolation for real server instances remain separate, planned concerns.

### Deduplication rules and accounting

Global content-based deduplication is implemented per file (see "Content storage"). Rules that remain in force:

- Deduplicate only by verified SHA-256 of actual bytes, never by filenames, version labels, or equal-looking source. Two files with different paths can share one `Artifact`; their `ServerDefinitionVersionFile` rows stay separate. Whole-archive hashes are not used, because archive timestamps, ordering, and compression settings change them without changing the extracted files.
- Two versions reference the same `Artifact` for a file when its bytes are identical. Their change notes, manifests, and other metadata can still differ; each version keeps its own manifest pair.
- Keep authorization checks on the owning definition/version and its file mappings. Do not reveal whether another user has already uploaded a particular hash through response messages, API behavior, or materially different response timing.
- Simultaneous uploads are handled by the unique constraint on `Artifact.Sha256` plus reuse of the verified existing blob.
- Maintain reference tracking. Delete a physical blob only when no retained version/file mapping refers to it and a race-safe garbage-collection policy confirms it is safe. Removing one user's definition must not remove bytes still referenced by another user's version.
- Neither successful deduplication nor knowledge of a hash grants access to a private definition or permission to execute its content.

The storage accounting policy must stay explicit: physical storage measures unique stored bytes, while logical usage measures the bytes referenced by a definition's file mappings. The implemented per-definition limit uses logical bytes. Shared bytes must not erase logical ownership or access boundaries. Per-user storage quotas, pricing, and billing remain undecided.

### Immutability and retention

Do not overwrite the bytes at an existing artifact's storage key or repoint its content metadata. Changed bytes require another artifact identity (a different hash). Editing change notes requires no new artifact because change notes are outside the file content.

Retain an artifact while a retained version's file mapping needs it, especially when an instance references that version. The dependency chain is `ServerInstance` -> `ServerDefinitionVersion` -> `ServerDefinitionVersionFile` -> `Artifact`. The foreign keys from file mappings to versions and artifacts are `Restrict`, so neither can be removed while a mapping exists.

Archive and deprecation are not storage deletion. A version can be physically removed only when no instance references it and the applicable retention policy permits removal. Its artifacts can be removed only when no remaining retained version's file mapping references them.

Garbage collection must check both database references and external storage and be safe against concurrent publication. A simple age-based file cleanup is insufficient. **Implemented:** abort compensation and `CleanupAbandonedAsync` (which combines an age threshold with the database reference check and in-process claims). **Not implemented:** a scheduled job, and deletion of versions or of artifacts that lost their last mapping. Do not enable automatic artifact cleanup without a grace period and without the reference-safe checks above.

`Artifact.CreatedByUserId` identifies the creator of a shared artifact record. A later user reusing identical bytes does not become its creator. That user's definition/version ownership and audit fields record their use; the artifact record is not a complete upload history.

## 8. Deployment targets and agents

### Target types

| Value           | Meaning                                                         |
| --------------- | --------------------------------------------------------------- |
| `Local`         | User-controlled local execution environment with an agent.      |
| `Byoc`          | User-provided remote infrastructure connected through an agent. |
| `PlayViaHosted` | Environment allocated and managed by PlayVia.                   |
| `Test`          | Development/testing only: Docker on the machine running the API. |

The enum is `HostingMode` (`DeploymentTarget.HostingMode`). A hosting mode is not a cloud provider: `HostingProvider` rows (seeded, all disabled: AWS, Azure, Hetzner) describe provider integrations that BYOC or PlayVia-hosted targets may reference through `DeploymentTarget.HostingProviderId`. **Implemented:** only `Test` deploys; every user gets one implicit Test target on first use. It is enabled only when `ServerLifecycle:TestHostingEnabled` is true (Development configuration). `Local`, `Byoc` and `PlayViaHosted` have strategies that reject every operation with a clear "not available yet" message.

The baseline models one registered agent per target. Reconnecting or upgrading an agent should normally retain that registration instead of creating duplicate target agents.

`ServerInstance.OwnerUserId` and its target's owner must match. The composite foreign key supports this invariant. A single shared target row for multiple users is therefore outside this initial ownership model; multi-tenant hosted allocation requires a later explicit design.

### Target status

| Value      | Meaning                                                                  |
| ---------- | ------------------------------------------------------------------------ |
| `Pending`  | Target is registered but not yet verified/ready.                         |
| `Ready`    | Execution requirements are satisfied and an agent can accept work.       |
| `Offline`  | Target cannot currently be reached or its expected agent is unavailable. |
| `Disabled` | Administratively disabled; new execution must not be dispatched.         |

An agent heartbeat must not silently override an administrative disable decision.

### Agent status

| Value     | Meaning                                                        |
| --------- | -------------------------------------------------------------- |
| `Pending` | Registration or activation is incomplete.                      |
| `Online`  | Authenticated agent with a sufficiently recent heartbeat.      |
| `Offline` | No sufficiently recent heartbeat or connection is unavailable. |
| `Revoked` | Credentials have been revoked; work and reports are rejected.  |

Track `LastSeenAt` and agent software version. Store a verification hash of the agent credential, not its plaintext token. Define token generation, verification, rotation, and revocation in the agent-authentication service.

An agent may execute and report only for its own assigned target and relevant operations. Validate operation IDs, instance IDs, target assignment, and configuration revisions on every report. Heartbeat and execution timeouts are configurable policies still to be selected.

Offline does not mean the game server stopped. An unreachable agent cannot prove the actual runtime state. Preserve the desired state and reconcile actual state when communication resumes.

## 9. Server instances and their two states

An instance belongs to a user, uses one target, and references an exact `ServerDefinitionVersionId`. Never resolve its deployment contract dynamically as "latest version" during start or restart.

Changing the exact version requires a future explicit upgrade workflow with validation and compatibility handling. Publishing another version does not automatically upgrade existing servers.

### Desired state

| Value     | Meaning                                                        |
| --------- | -------------------------------------------------------------- |
| `Stopped` | The user wants a retained server whose runtime is not running. |
| `Running` | The user wants the server running.                             |
| `Deleted` | The user wants the runtime resources removed.                  |

Desired state expresses intent. It is not proof of an accomplished action. The application changes it when accepting an authorized command; workers and agents attempt to satisfy it.

### Runtime state

| Value          | Meaning                                                                        |
| -------------- | ------------------------------------------------------------------------------ |
| `Unknown`      | No sufficiently reliable observation of the current runtime state.             |
| `Provisioning` | Required runtime resources are being created.                                  |
| `Stopped`      | A provisioned runtime is confirmed not running.                                |
| `Starting`     | Start is in progress; readiness is not yet confirmed.                          |
| `Running`      | The defined running/readiness criterion has been confirmed.                    |
| `Stopping`     | Stop is in progress; shutdown is not yet confirmed.                            |
| `Failed`       | Provisioning/runtime/reconciliation failed and needs recovery or intervention. |
| `Deleting`     | Runtime resources are being removed.                                           |
| `Deleted`      | Required runtime cleanup is confirmed complete.                                |

The service must distinguish a failed operation from a failed runtime. For example, rejected configuration changes can leave the existing server running; they should not automatically change its runtime state to `Failed`.

Define the actual readiness test for `Running` in the execution contract. A process/container existing is not necessarily equivalent to a game server ready to accept players. Until readiness probes are designed, the UI must state the limited running criterion used.

### Main transitions

| Event               | Expected runtime progression                                                           | Desired state                              |
| ------------------- | -------------------------------------------------------------------------------------- | ------------------------------------------ |
| Create              | `Unknown` -> `Provisioning` -> `Stopped`                                               | `Stopped` for the initial create workflow. |
| Start               | `Stopped` -> `Starting` -> `Running`                                                   | `Running`.                                 |
| Stop                | `Running` -> `Stopping` -> `Stopped`                                                   | `Stopped`.                                 |
| Restart             | `Running` -> `Stopping` -> `Stopped` -> `Starting` -> `Running`                        | Remains `Running`.                         |
| Delete              | Current retained state -> `Deleting` -> `Deleted`                                      | `Deleted`.                                 |
| Execution failure   | Appropriate transitional state -> `Failed`, if runtime failure is actually established | Preserve accepted intent.                  |
| Lost observation    | Last observed state -> `Unknown` when observation becomes unreliable                   | Preserve accepted intent.                  |
| Recovery inspection | `Unknown`/`Failed` -> verified actual state                                            | Reconcile with current intent afterward.   |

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

`ServerOperation` is the durable command ledger. A database insert is not evidence that work was delivered or executed. The agent protocol still needs implementation.

### Implemented lifecycle pipeline

`ServerLifecycleService` validates a request, saves intent and a `Pending` operation in one transaction and dispatches it to Hangfire (`servers` queue, no automatic retries). `ServerLifecyclePipeline` claims the operation with a row-version compare-and-swap (`Pending` -> `Running`); a duplicate dispatch of an already running operation does nothing. At most one operation per instance may be `Pending` or `Running`, enforced by `ServerLifecyclePolicy` and a filtered unique index. Start, stop and delete requests accept an optional idempotency key scoped to the instance; create requests use a key scoped to the requesting user.

Each operation persists its current `Stage`, a stable `StageCode`, a safe `StatusMessage`, and on failure `ErrorCode`, `ErrorMessage` and safe `IssuesJson`. A stage counts as completed only when the next one has been entered. Stages per type:

| Type     | Stages                                                                                                                           |
| -------- | -------------------------------------------------------------------------------------------------------------------------------- |
| `Create` | `validating_request`, `resolving_version`, `preparing_artifacts`, `applying_configuration`, `creating_container`, `starting_server`, `verifying_runtime` |
| `Start`  | `validating_request`, `starting_server`, `verifying_runtime`                                                                     |
| `Stop`   | `validating_request`, `stopping_server`, `verifying_runtime` (shutdown confirmed by inspection)                                  |
| `Delete` | `validating_request`, `removing_resources`, `verifying_runtime` (removal confirmed by inspection)                                 |
| `Stop`/`Restart` with options | optional `warning_players` (cancellable countdown), then stop (graceful or immediate), and for restart start and readiness |
| `UpdateConfiguration` | `validating_request`, optional `creating_backup` (mock), `stopping_server`, `preparing_artifacts`, `applying_configuration`, `creating_container` (recreation with the same volumes), `starting_server`, `verifying_runtime` |
| `ManageMods`/`ManageWorlds` | uploads: `validating_request`, `applying_file_changes`; activation: `validating_request`, optional `creating_backup`, `stopping_server`, `applying_file_changes`, `starting_server`, `verifying_runtime` |

Plans are payload-aware: optional steps appear only when requested. These operations, cancellation and their limitations are documented in [adapters-and-server-management.md](adapters-and-server-management.md).

Failures are classified (for example `configuration_invalid`, `version_unavailable`, `artifacts_unavailable`, `container_runtime_unavailable`, `container_policy_violation`, `container_create_failed`, `server_start_failed`, `server_not_ready`, `server_stop_failed`, `server_remove_failed`, `operation_timed_out`, `operation_cancelled`, `operation_interrupted`). Messages never contain runtime output, paths, container IDs or configuration values; details go to the server log with the operation and correlation IDs. A failed `Create` removes whatever it created; a cleanup failure is added as a `cleanup_failed` issue without replacing the primary error. After any failure the runtime is inspected again and the observed state is recorded (`Unknown` when it cannot be verified).

Recovery policy: every minute, `Pending` operations older than one minute are dispatched again, and `Running` operations older than `ServerLifecycle:StaleRunningAge` (25 minutes; longer than the 20-minute `OperationTimeout`) are finished as `operation_interrupted` after re-observing the runtime. Nothing is executed twice.

Readiness for `Running` (Test hosting): the declared container health check of the monitored service when it has one, otherwise a TCP connection to the version's game port, otherwise every container running and none unhealthy.

### Operation types

| Value                 | Responsibility                                                                  |
| --------------------- | ------------------------------------------------------------------------------- |
| `Create`              | Provision the runtime resources for a new instance.                             |
| `Start`               | Start a retained instance using its pinned deployment contract.                 |
| `Stop`                | Stop its running runtime without deleting the instance.                         |
| `Restart`             | Execute a controlled stop/start sequence. **Implemented.** |
| `UpdateConfiguration` | Apply a particular validated configuration revision. **Implemented** (Test hosting). |
| `Delete`              | Stop if necessary and remove the runtime resources required by deletion policy. |
| `ManageMods`          | Stage, activate or deactivate mods of a compatible runtime. **Implemented.** |
| `ManageWorlds`        | Stage or activate a world of a compatible runtime; every world keeps its name, and the replaced world is kept under the name the owner chose. **Implemented.** |

### Operation statuses

| Value       | Meaning                                                      |
| ----------- | ------------------------------------------------------------ |
| `Pending`   | Accepted and waiting to be claimed/executed.                 |
| `Running`   | Claimed and executing.                                       |
| `Succeeded` | The requested result is confirmed.                           |
| `Failed`    | Execution failed; error details are recorded.                |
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

Create an instance pinned to that version and target. Set configuration revision to 1. **Decided:** the create workflow provisions and then starts the server; its desired state is `Running` from acceptance. The Create Server wizard submits the request, reports that creation has started (not finished) and opens My Servers after about five seconds.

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

**Implemented (Test hosting):** deletion stops and removes the instance's containers, networks and named volumes (its game data) and its durable workspace, confirms removal by inspection, then sets runtime state `Deleted` and `DeletedAt`. A failed deletion keeps desired state `Deleted` and can be requested again.

### Drafts

`ServerDraft` stores Create Server wizard selections: version, name, configuration values, hosting mode and optional target and provider. Saving a draft creates no instance, operation or infrastructure, and deleting it removes only the draft row. Draft values are checked structurally on save (a draft may be incomplete) and fully, like any create request, when the draft is launched; a draft whose version is no longer offered is listed as not launchable. Every draft request is owner-scoped; another user's draft is reported as missing.

### Monitoring

Monitoring returns point-in-time snapshots and never changes lifecycle state. Container monitoring (`IContainerMonitor`) goes through the hosting mode's deployment strategy and reports running state, health, CPU and memory as the runtime provides them. Game monitoring (`IGameMonitor`) uses the adapter named in `ServerDefinitionVersion.MonitoringConfigurationJson`, which is separate from the user manifest, validated at upload against the registered adapters and frozen with the version, for example `{"game":{"type":"minecraft-slp","service":"minecraft","port":25565}}`. The Minecraft Server List Ping adapter reports version, protocol, online and maximum players and the MOTD; SLP cannot provide TPS or mod state. Capabilities beyond SLP (TPS, MSPT, entities, player names, console, mods, worlds, configuration, history) come from the separate adapter and feature registry, verified per version; see [adapters-and-server-management.md](adapters-and-server-management.md). Snapshots are cached for 10 seconds, bounded in concurrency and time, and a failure only affects that server's snapshot.

The My Servers API calculates uptime from `ServerInstance.RunningSince` at request time and returns aggregates (total, running, online players); the monthly cost is a labelled placeholder until billing exists. The page refreshes through ordinary REST polling (30 seconds by default, configurable per browser).

## 14. Archiving, quotas, and creator cleanup

Avoid forcing a creator to keep a definition actively published merely because another user runs it. Archiving removes it from new-instance availability and active-definition quota while keeping required historical content.

Archiving is not deletion of dependent users' servers and does not grant the creator access to those servers. Other users' instances and configuration remain owned by those users.

Reactivation is an authorized workflow that re-checks applicable quotas and eligibility. A creator must not bypass active limits by repeatedly changing visibility or status.

Active-definition usage, retained version storage, physical artifact bytes, and active server-instance usage are different metrics. Archived content still consumes storage even if it is excluded from active-definition quota. Deduplication reduces stored bytes, but shared physical bytes do not erase logical ownership or access boundaries.

No per-user numerical limits, pricing tiers, storage billing model, or quota tables are finalized here. The only implemented storage limits are the technical upload defaults of section 7, including the 100 MiB per-definition logical limit; they are not a product quota. Define per-user quotas before quota enforcement is implemented.

## 15. Secrets

Store an encrypted payload and an encryption-key identifier. Keep actual keys outside the ordinary database rows. The encryption service must define a versioned authenticated encryption format, key management, and rotation before real credentials are stored.

Only the owner and explicitly authorized system workflows may resolve a secret. Validate secret references during both configuration acceptance and execution. A GUID inside JSON is not a foreign key and does not automatically enforce secret ownership or protect against secret deletion.

Resolve secrets only when required for authorized execution. Public DTOs return permitted metadata or references, not plaintext or encrypted payloads. Scrub credentials from logs, errors, packages, operation output, and runtime metadata.

Referenced-secret rotation and deletion require a defined policy. Explicitly check JSON references or introduce reference tracking when stronger lifecycle guarantees are needed. Do not claim the current schema already supplies relational protection for references embedded in JSON.

## 16. Layer responsibilities

| Layer          | Business implementation responsibility                                                                                                          |
| -------------- | ----------------------------------------------------------------------------------------------------------------------------------------------- |
| Domain         | Entities, domain enums, invariants, and controlled lifecycle operations.                                                                        |
| Application    | Use cases, authorization, validation, DTOs, entity/DTO mapping, repository interfaces, current-user interface, and orchestration.               |
| Infrastructure | EF persistence/configurations, Identity stores, artifact storage, external game catalog adapter, secret encryption, and execution integrations. |
| API            | HTTP routes, authenticated request identity adapter, request/response handling, dependency composition, and error/status translation.           |
| Agent/executor | Actual runtime inspection and commands, integrity checks, safe retries, and authenticated progress/results.                                     |
| React          | Input UI and state display; uses server-side authorization and validation results.                                                              |

Controllers call application services. Services use abstractions and domain behavior; repositories implement persistence. DTO mapping does not assign protected ownership, publication, audit, or runtime-state fields directly from client input.

Keep each entity's mapping in a separate `IEntityTypeConfiguration<T>`. Apply the configuration assembly once after Identity's base model. Common configuration handles shared persistence fields; request audit stamping happens during saving.

Database constraints, service checks, and agent validation complement one another. Unique/foreign keys do not implement authorization, publication validation, or distributed runtime reconciliation.

## 17. Errors and user-visible behavior

Return useful operation IDs for accepted asynchronous actions. The user should be able to distinguish waiting, executing, completed, failed, and offline/unverified states.

Use consistent API error categories for invalid input, missing/inaccessible resources, authorization failure, lifecycle/concurrency conflict, and unavailable execution environments. Avoid leaking another user's resources or credentials in error details.

Display desired state and observed state without claiming success prematurely. A published catalog version is not a deployed instance, an uploaded package is not a published version, and an accepted command is not a completed action.

Surface safe operation failure details and recovery options. Preserve correlation information for diagnosis while excluding secrets. The exact HTTP response contracts and UI update mechanism are to be specified with the services/controllers.

## 18. Implementation acceptance scenarios

Before considering the associated feature complete, verify its applicable scenarios:

1. Disabling a game blocks new instances but allows existing servers to start/stop.
2. Deprecating/archiving definitions or versions preserves existing pinned deployments.
3. Published deployment content cannot be overwritten, while change notes can be corrected.
4. Equal file bytes uploaded by different users or in different versions reuse one shared immutable `Artifact` without sharing authorization; each version keeps its own path mappings; different bytes never overwrite existing content.
5. A retained version/instance prevents required file-content cleanup.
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
16. Shared artifact/file-content reuse does not expose private definitions, file-existence information, or credentials.
17. An upload fails fast and saves nothing when its manifest, archive, tokens, rendering, smoke test, or storage step fails; an undeclared or malformed PlayVia token is rejected with a declare-or-escape message; an escaped token stays literal after rendering.
18. A failed or cancelled upload leaves no running test containers, no workspaces, and no unreferenced blobs that it created, and never returns secrets, test values, absolute paths, or raw container output.
19. A missing Docker/Compose runtime fails the upload with `container_runtime_unavailable` instead of skipping the smoke test.
20. Configuration fields support the declared scalar and multi-choice types; text regexes and numeric min/max constraints validate defaults and supplied values, use optional custom messages, and cannot hang backend validation.

These are acceptance criteria for implementation, not a report of already executed tests.

## 19. Outstanding decisions

Resolve these when implementing the relevant feature; do not treat them as existing functionality:

| Area              | Decision still required                                                                                                                                                                                          |
| ----------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Authentication    | User login/session or token scheme, agent credential protocol, and exact user/agent identity claims.                                                                                                             |
| Manifest contract | Schema evolution beyond version 1, token targets other than file tokens (for example arguments or per-instance environment injection), and destination-format escaping of user-supplied values at deploy time. |
| Packaging         | Reproducible builds, execution approval for real instances, pinned external runtime dependencies, and a Docker-outside-of-Docker bind-mount path mapping for package bind mounts.                                |
| Runtime readiness | Readiness for non-Test hosting modes (Test hosting is decided, see section 10) and for real server instances beyond (the upload smoke test already uses a request-supplied `ComposeHealthCheck`, `Tcp`, or `Http` probe), and other container runtimes.                      |
| Delivery/recovery | Agent dispatch protocol and acknowledgments, executor leases for faster restart recovery (Test hosting uses Hangfire, atomic claims and the stale-age recovery of section 10).                                                                                                           |
| Configuration     | Hot-reload rules and rollback/history requirements. Decided for Test hosting: a change recreates the container with the same volumes (see adapters-and-server-management.md). |
| Retention         | Instance/operation history, game data, real backups (only a labelled mock exists), retired versions, scheduling and enabling the storage cleanup (`CleanupAbandonedAsync`) with a grace period, and account deletion.                               |
| Quotas            | Per-user active-resource counts, retained-storage accounting, product limits above the technical upload defaults, and administrator overrides.                                                                   |
| Hosting           | Allocation/isolation for PlayVia-hosted servers and a model for shared hosts.                                                                                                                                    |
| Secrets           | Encryption envelope, key storage/rotation, reference tracking, and deletion behavior.                                                                                                                            |
| API/UI contracts  | Upload endpoint and UI, a user-facing upload status endpoint and live progress delivery, instance commands, error mappings, idempotency comparison rules, and cancellation.                                      |
| Storage           | An object-storage implementation of `IArtifactBlobStore`, and production wiring of the storage and container-runtime settings.                                                                                   |

Update this document whenever an outstanding item is decided or an implemented behavior changes. Keep the distinction between intended behavior and completed implementation visible.
