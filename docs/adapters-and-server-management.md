# Adapters, Features and Server Management

Last updated: 2026-10-28

This document describes the adapter and feature registry, how definition
versions declare and verify capabilities, the Minecraft adapter, the server
details page (`/my-servers/{id}`, also reachable as `/myservers/{id}`) and the
management operations behind it. Everything below is **implemented** unless it
is marked as mocked, unavailable or coming soon.

## 1. Adapter and feature registry

The registry is database-backed reference data:

| Table                            | Content                                                                                                            |
| -------------------------------- | ------------------------------------------------------------------------------------------------------------------ |
| `GameAdapters`                   | Stable `Key`, name, description, `Status` (`Available`, `Disabled`, `ComingSoon`), applicability text, supported games (`provider:id`). |
| `AdapterFeatures`                | Per adapter: stable `Key`, name, description, `Category`, `Status`, human-readable `Requirements`, metric `Unit`.  |
| `ServerDefinitionVersionFeatures`| Per version: the declared feature and its persisted verification result (`Verified`) with a reason.               |

Rows are seeded by the `AddAdapterRegistryAndServerManagement` migration from
`AdapterCatalog` (Application), the single source of the seed values. Changing a
catalog entry requires a new migration.

Implementations stay in code. `IGameAdapter` (validation), `IGameRuntimeAdapter`
(live metrics, console commands) and `IGameContentAdapter` (mods and worlds) are
matched to registry rows **by key**; nothing is loaded from database rows. A test
asserts that every registered feature of the Minecraft adapter has a code
implementation and vice versa.

To add an adapter: add an `AdapterCatalogEntry` and a migration, implement the
interfaces, register the implementation with
`services.TryAddEnumerable(ServiceDescriptor.Singleton<IGameAdapter, ...>())`
in `AddGameAdapters`, and add tests. The general version workflow does not change.

### Availability states shown to users

`ServerCapabilityEvaluator` decides, per server and feature, in this order:

1. Registry status: `ComingSoon` and `Disabled` features are never usable.
2. Version: no adapter → **Unknown** ("not verified"); feature not declared or not
   verified → **Unsupported** with the reason.
3. Hosting mode: the deployment strategy must be available and give PlayVia
   runtime access (only **Test** hosting does today) → otherwise **Unavailable**.
4. Server state: provisioned runtime, and a running server for live features
   (metrics, player list, console) → otherwise **Unavailable** ("Start the server…").

The same evaluation drives the UI (disabled controls with the reason) and
guards every backend endpoint (`feature_unavailable`, HTTP 409). Being
Minecraft, or being an official definition, never implies support.

## 2. Declaring and verifying features in a version

A version upload may carry `AdapterConfigurationJson` (next to the existing
`MonitoringConfigurationJson`):

```json
{
  "adapter": "minecraft",
  "service": "minecraft",
  "runtime": { "distribution": "fabric", "gameVersion": "1.21.1" },
  "features": ["player-count", "tps", "mod-management"]
}
```

The upload pipeline runs a new stage, `validating_features`, after token
validation. `AdapterConfigurationValidator`:

1. parses the configuration (16 KiB limit, known properties only, unique keys);
2. requires a registered, `Available`, implemented adapter whose supported games
   include the definition's game;
3. requires each feature to be registered for that adapter, `Available` and
   implemented (declaring `loaded-chunks` or `container-cli` fails: coming soon);
4. reads the package's Compose source (`ComposeServiceReader`, YAML merge keys in
   the adapter service are rejected because they could hide values);
5. lets the adapter verify the declared runtime against the service and evaluate
   every declared feature.

Any declared feature that is not verified fails the upload with
`adapter_configuration_invalid` and one issue per problem, for example
"Mod management cannot be supported: Vanilla servers do not load mods." Nothing
is saved. On success the normalized configuration, `GameAdapterId`,
`FeaturesVerifiedAt` and one `ServerDefinitionVersionFeatures` row per feature
are saved in the version's transaction and frozen with it. A version without
an adapter configuration is valid; its features are reported as Unknown.

## 3. The Minecraft adapter

### Runtime verification

For the `itzg/minecraft-server` image the adapter verifies:

| Compose value  | Rule                                                                                       |
| -------------- | ------------------------------------------------------------------------------------------ |
| `TYPE`         | Must match `runtime.distribution` (`vanilla`, `paper`, `purpur`, `fabric`, `quilt`, `forge`, `neoforge`). Default `VANILLA`. |
| `VERSION`      | Must match `runtime.gameVersion` (`latest` or a release such as `1.21.1`). Snapshots are rejected. |
| `ENABLE_RCON`  | Anything but `true` removes the console (`rcon-cli`).                                       |
| `LEVEL`, `UID`, `GID` | Must be fixed values; they define the folder layout and file owner.                  |

A PlayVia token in `TYPE` or `VERSION` makes the runtime unverifiable, so every
distribution- or version-dependent feature is unsupported. Other images can
verify only `player-count` (Server List Ping); console, layout and shutdown
behavior cannot be verified and are never claimed.

### Features

| Feature                 | Source / requirement                                                                 | Status |
| ----------------------- | ------------------------------------------------------------------------------------ | ------ |
| `player-count`          | Server List Ping; needs a `minecraft-slp` monitor for the adapter's service          | Implemented |
| `player-list`           | `list` through `rcon-cli`                                                            | Implemented |
| `tps`                   | `tick query` (Minecraft 1.20.3+): `min(target rate, 1000 / average tick ms)`         | Implemented |
| `mspt`                  | `tick query` average tick time (1.20.3+)                                             | Implemented |
| `loaded-entities`       | `execute if entity @e` (1.13+)                                                       | Implemented |
| `loaded-chunks`         | No vanilla command reports it; needs a metrics plugin integration                    | Coming soon (always unsupported) |
| `player-history`        | Periodic Server List Ping samples (section 6); needs `player-count`                  | Implemented |
| `graceful-shutdown`     | itzg image saves on a stop signal; countdown also needs `game-commands`              | Implemented |
| `game-commands`         | `rcon-cli` console                                                                   | Implemented |
| `container-cli`         | Deliberately not offered (no container or host shell)                                | Coming soon (unavailable) |
| `managed-configuration` | itzg image applies its environment to `server.properties` on every start             | Implemented |
| `mod-management`        | Fabric, Quilt, Forge or NeoForge on the itzg image                                   | Implemented |
| `world-management`      | Single-folder worlds (not Paper/Purpur, which split dimensions)                      | Implemented |

Console output is parsed from the English vanilla feedback. Unrecognized output
yields an *unavailable* value with a message; nothing is estimated. Console
commands run as `rcon-cli -- <command>`: `--` ends rcon-cli's option parsing so
a command can never become `--host` or `--password` (verified against the real
image).

## 4. Live metrics, console and history API

All routes are under `api/my-servers/{serverId}` and are owner-scoped; another
user's server is reported exactly like a missing one (404).

| Route                                  | Purpose |
| -------------------------------------- | ------- |
| `GET details`                          | Server card, definition (official or community), adapter, feature availability, allowed actions, configuration revision, `RunningSince`. |
| `GET metrics`                          | Live metrics with a `state` per metric (`available`, `notRunning`, `unsupported`, `unavailable`) and player names when verified. Cached per server for `MonitoringCacheDuration`. |
| `GET metrics/history?metric=player-count&hours=24` | Recorded samples for 1–168 hours. |
| `POST console`                         | One game command; rate limited to 30 per minute per user. |
| `GET/PUT configuration`                | Managed configuration (section 7). |
| `POST restart`, `POST stop` (on My Servers) | Shutdown modes and countdown (section 5). |
| `POST operations/{operationId}/cancel` | Cancels a pending operation or a running countdown. |
| `GET mods`, `POST mods/uploads`, `POST mods/activate`, `POST mods/deactivate` | Section 8. |
| `GET worlds`, `POST worlds/uploads`, `POST worlds/activate` | Section 8. |
| `GET backups`                          | Mock backup records (section 9). |

Console commands are validated server-side (`GameCommandPolicy`): one printable
line, at most 256 characters, starting with a command name; `stop`, `restart`,
`reload` and `end` are rejected so lifecycle changes go through tracked
operations. Output is stripped of formatting codes and control characters and
truncated to `MaxConsoleOutputCharacters`. The command name, user and server are
logged for audit.

## 5. Stop and restart

`POST stop` and `POST restart` accept `ServerShutdownRequest`
(`mode`: `graceful` | `immediate`, `warnPlayers`, `idempotencyKey`):

- **Graceful** stops with `ServerLifecycle:GracefulStopTimeout` (60 s) so the game
  can save. Without a verified `graceful-shutdown` feature the UI says that saving
  is not verified.
- **Immediate** kills the containers; the UI warns about unsaved progress.
- **warnPlayers** (graceful only, needs verified `graceful-shutdown` and
  `game-commands`) broadcasts an in-game countdown of
  `ShutdownWarningDuration` (5 minutes) at 5, 4, 3, 2, 1 minutes, 30 and 10
  seconds. The operation stays in the `warning_players` stage and polls for
  cancellation; a cancelled countdown finishes the operation as `Cancelled`
  and leaves the server running. Delivery counts are stored in `ResultJson`.

Restart is stop, confirmed observation, start and readiness on the same pinned
version and volumes. Conflicting operations are rejected by
`ServerLifecyclePolicy` and the active-operation unique index (409
`operation_in_progress`); restart requires a running server.

## 6. Player-count history

`PlayerHistoryJob` runs every minute (Hangfire `playvia:player-history`,
`default` queue). Each run selects at most `MaxHistoryServersPerRun` (50)
running servers whose version verified `player-history` and whose newest sample
is older than `PlayerHistoryInterval` (5 minutes), reads them through the
bounded monitoring service, and writes a `ServerMetricSamples` row only for an
actual observation; an unreachable server produces no sample. Samples older
than `MetricRetention` (7 days) are deleted in bounded batches. The UI draws
gaps where no sample exists.

## 7. Configuration changes and persistent volumes

`PUT configuration` validates the values against the pinned manifest (same rules
as Create Server), requires the backup decision (section 9) and the
`expectedRevision`. The instance's configuration and revision are updated in the
same transaction as the `UpdateConfiguration` operation; a stale revision is a
409 `configuration_changed`. The operation:

1. rejects itself if a newer revision was accepted meanwhile (`configuration_superseded`);
2. records the (mock) backup if requested;
3. stops a running server gracefully;
4. renders the package into a disposable copy first, then into the server's
   workspace;
5. recreates the containers with `docker compose up --no-start --force-recreate`
   under the same per-instance project name, which reattaches the same named
   volumes; the volume list is compared before and after, and a missing volume
   fails the operation (`server_storage_mismatch`) instead of starting with empty
   data. Recreation never runs `down --volumes`, also not on failure;
6. starts the server again if it was running and reports success only after readiness.

**Limitations.** New values reach the container through its package (for
example environment variables). PlayVia never rewrites files stored in a volume.
Whether a changed environment updates such files depends on the image: the
itzg image rewrites `server.properties` on every start, which is why
`managed-configuration` is verified only for it. Other images may generate files
only once; PlayVia gives them no such guarantee. Volumes are never reset to
apply a change.

### Stable volume mapping

Every server runs as the Compose project `playvia-server-<instance id>`, so a
logical volume `data` is always the managed Docker volume
`playvia-server-<id>_data`. The container security policy now rejects a fixed
`volumes.<name>.name`, which could make servers share storage. The volume names
are recorded in `ServerInstance.RuntimeMetadataJson` after creation and every
recreation. Bind mounts are never used for persistence (existing policy).

## 8. Mods and worlds

### Upload validation

Uploads are multipart ZIP files. They are untrusted and go through the existing
`ZipPackageArchiveReader` with `ServerContent` limits:

| Setting (`ServerContent:Mods:*` / `ServerContent:Worlds:*`) | Mods default | Worlds default |
| --------------------------------------------- | ------------ | -------------- |
| `MaxArchiveBytes`                             | 64 MiB       | 256 MiB        |
| `MaxFileBytes`                                | 64 MiB       | 256 MiB        |
| `MaxTotalUncompressedBytes`                   | 128 MiB      | 1 GiB          |
| `MaxEntryCount`                               | 200          | 20000          |
| `MaxDirectoryDepth`                           | 2            | 12             |

The request bodies are capped at 128 MiB and 512 MiB. Inspection rejects path
traversal, absolute paths, symlinks and special files, case/Unicode collisions,
duplicates, encrypted or corrupt entries and compression bombs before anything is
extracted; extraction counts the real bytes. Then the adapter validates content:

- **Mods**: only `.jar` files at the archive root with safe names; each JAR must
  contain the server loader's metadata (`fabric.mod.json`, `quilt.mod.json`,
  `META-INF/mods.toml`, `META-INF/neoforge.mods.toml`; Quilt also accepts Fabric
  mods). The mod ID, version and declared Minecraft range are shown; a matching
  loader is explicitly *not* presented as a compatibility guarantee.
- **Worlds**: exactly one `level.dat`, at the root or in one top-level folder;
  every file must be inside the world folder; executables, scripts and JARs are
  rejected; `session.lock` is dropped.

Accepted files are stored in a durable upload directory
(`<Storage:ServerDirectory>/uploads/<upload id>`) and an operation is queued.
Server content is per-server data, so it is not added to the global
content-addressed artifact store.

### Staging and activation

Paths come only from the adapter's layout (itzg: `/data/mods`,
`/data/unloaded_mods`, `/data/<LEVEL>`, `/data/playvia_worlds`). Clients send
file or world names, which must be a single safe path segment
(`ServerContentNamePolicy`). File work uses fixed argument lists without a shell:
`docker cp` into the service container (works on stopped containers), and
`mkdir -p`, `mv -n -T`, `chown`, `find` through `docker compose exec` (running)
or a temporary `docker compose run --rm --no-deps --pull never --entrypoint …`
container of the same service and volumes (stopped).

| Operation          | Behavior |
| ------------------ | -------- |
| Mod upload         | Copies files into `unloaded_mods`, sets the file owner; rejected if any name already exists in either folder. No restart. |
| Mod activate/deactivate | Moves one file between `unloaded_mods` and `mods` with `mv -n -T` (never overwrites), verifies the result, stops a running server before and starts it after. |
| World upload       | Copies the world to `playvia_worlds/<name>`; rejected if the name exists or is the active world. |
| World activate     | Requires `confirmReplace`. Stops the server, moves the active world to `playvia_worlds/<active>-replaced-<UTC timestamp>` (kept, never deleted), moves the staged world into place, verifies, and starts the server again. If the second move fails, the previous world is moved back. |

Upload directories are deleted when the operation finishes or fails. **Known
limitation:** cancelling a *pending* upload operation leaves its upload directory
until removed manually.

## 9. Backups (mock)

Changes to persistent data (mod activation/deactivation, world activation,
configuration changes) require a `BackupDecision`: either `backupRequested`, or
`proceedWithoutBackup` after a second explicit confirmation in the UI. The backend
rejects a request with neither (`backup_decision_required`). Harmless uploads into
staging folders do not ask.

`MockServerBackupService` only records a `ServerBackups` row (`IsMock = true`,
status `MockRecorded`) in a `creating_backup` stage. It never reads, copies or
deletes server data; nothing can be restored, and the UI and API say so. A real
backup service replaces `IServerBackupService` without changing callers.

## 10. Hosting modes

| Mode           | Lifecycle | Runtime access (metrics, console, files, configuration) |
| -------------- | --------- | -------------------------------------------------------- |
| Test           | Implemented (when `TestHostingEnabled`) | Implemented |
| Local          | Not available (needs the agent) | Unavailable |
| BYOC           | Not available | Unavailable |
| PlayVia Hosted | Not available | Unavailable |

## 11. Frontend

- `MyServersDetailsPage` loads `GET details` with the generated Orval hook and
  validates the route ID; it shows a skeleton on first load, a not-found state
  for 404 (missing, deleted or another user's server) and a retryable error
  otherwise. Refreshes keep the last data and show "Updated … ago".
- REST polling uses `usePollingRefresh` with the per-browser interval (30 s
  default), 5 s while an operation runs; mods and worlds are not auto-polled
  because listing them may start a temporary container. A finished operation and
  every mutation invalidate the server's queries and the My Servers list.
- Tabs: General (metadata, uptime from the backend, live metrics, players,
  features), Performance (player-count history chart with ranges, gaps and a
  data table), Management (game console, container CLI marked unavailable,
  managed configuration), Mods, Worlds and Backups. Unavailable features keep
  their tab and show the reason with disabled controls.
- Stop and Restart open a confirmation dialog with both modes explained and the
  countdown option; the My Servers cards use the same dialog and add Restart and
  a Details link.

Regenerate the API client after backend contract changes, with the API running:

```bash
cd src/PlayVia/PlayVia.React
npx orval --config orval.config.ts --formatter prettier   # same as npm run generate:api
```

## 12. Configuration reference

| Setting                                   | Default | Meaning |
| ----------------------------------------- | ------- | ------- |
| `ServerLifecycle:GracefulStopTimeout`     | 60 s    | Grace period of graceful stops. |
| `ServerLifecycle:ShutdownWarningDuration` | 5 min   | In-game countdown length. |
| `ServerLifecycle:ConsoleCommandTimeout`   | 10 s    | One console command. |
| `ServerLifecycle:FileCommandTimeout`      | 2 min   | One file command. |
| `ServerLifecycle:MaxConsoleOutputCharacters` | 8000 | Console output limit. |
| `ServerLifecycle:PlayerHistoryInterval`   | 5 min   | Minimum time between samples per server. |
| `ServerLifecycle:MetricRetention`         | 7 days  | Sample retention. |
| `ServerLifecycle:MaxHistoryServersPerRun` | 50      | Servers sampled per job run. |
| `ServerContent:*`                         | see section 8 | Upload limits. |
