# Adapters, Features and Server Management

Last updated: 2026-10-29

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
| `AdapterFeatures`                | Per adapter: stable `Key`, name, description, `Category`, `Kind` (`Query`, `Console`, `Management`), stable `DisplayOrder`, `Status`, human-readable `Requirements`, metric `Unit`. |
| `ServerDefinitionVersionFeatures`| Per version: the declared feature and its persisted verification result (`Verified`) with a reason.               |

Rows are seeded by migrations from `AdapterCatalog.All` (Application), which
lists one entry per game; each game's entry lives with its adapter (for
example `Adapters/Minecraft/MinecraftCatalog`). Changing an entry requires a
new migration.

Implementations stay in code. `IGameAdapter` (validation), `IGameRuntimeAdapter`
(live metrics, console commands), `IGameAdministrationAdapter` (kick, messages,
whitelist, operators) and `IGameContentAdapter` (mods and worlds) are matched to
registry rows **by key**; nothing is loaded from database rows. Every
implementation must be registered, but a registered feature may have no
implementation (for example `server-password` for Minecraft, which has no join
password): it is shown everywhere as unsupported ("Not implemented by the
adapter") and cannot be declared by a version (`feature_not_implemented`).
`ServerFeatureDto.requirements` carries the registry's requirement text (for
example "requires RCON to be enabled and configured for this server"), which
the UI shows wherever a value or control is missing.

`Kind` decides where a feature appears on the details page: `Query` features in
**General → Live Game Statistics**, the `Console` feature in **Management → Game
Server Console**, and every `Management` feature as its own accordion in
**Management → Managed Config**. `DisplayOrder` is the only ordering; the UI never
reorders by support or response order.

The **container command line and the file manager are not adapter features.**
They are capabilities of the hosting runtime (like container CPU/memory) and are
evaluated per server by `ServerCapabilityEvaluator.EvaluateRuntime` (the file
manager does not need a running server). The former `container-cli` registry
row was removed by the `RefineFeatureRegistryForServerDetails` migration.

### Shared code is game-neutral

Code outside a game's adapter folder (`Application/Services/Adapters/<Game>`,
`Infrastructure/Monitoring/<Game>…`) and the whole frontend know no game. Every
game rule, format and explanation comes through the adapter interfaces:

| Shared behavior | Where the game's rule comes from |
| --------------- | -------------------------------- |
| Removing formatting codes from console replies and logs | `IGameAdapter.RemoveFormatting` (default: none) |
| Player-name and message limits in the UI | `IGameAdministrationAdapter.GetAdministrationRules` → `ServerDetailsDto.administration` (the Plan methods stay the authority) |
| Mod file names, world folders, upload hints | `ContentLayout.ModFileExtension`, `WorldMarkerFile` (null: every folder is a world), `ModUploadHint`, `WorldUploadHint` → `uploadHint` of `GET mods`/`GET worlds` |
| The active world's name | `ContentLayout.WorldNameFile` and `IGameContentAdapter.ReadActiveWorld`/`WriteActiveWorld` |
| MOTD limits, input help and how a change applies | `MotdSetting.MaxLength`, `MaxLines`, `InputHelp`, `ApplyBehavior`, `AppliesAfterRestart` → `GET motd`; validation by `IGameSettingsAdapter.ValidateMotd` |
| Credentials in files | `IGameFileAdapter.GetProtectedFiles`, `Redact`, `Restore` (the file's format is the adapter's business) |
| Registry rows and requirement texts | The game's catalog entry |

The frontend only checks what is game-independent (lengths and line counts
from the DTOs, control characters) and shows the backend's texts; the backend
validates every request through the adapter. The only places that name a game
are its registrations: `AddGameAdapters` (`services.AddMinecraftAdapter()`),
`AddInfrastructure` (`services.AddMinecraftMonitoring()`) and
`AdapterCatalog.All`.

To add a game: add its catalog entry (and a migration), implement the
interfaces in its own folder, register it with one extension method in
`AddGameAdapters` (and a monitor in `AddInfrastructure` if it has one), and add
tests. A new `Management` feature key additionally needs a panel in
`MyServersManagedConfigSection`; existing keys (`motd`, `world-management`,
`mod-management`, …) work for every game that implements them. The general
version workflow does not change.

### Availability states shown to users

`ServerCapabilityEvaluator` decides, per server and feature, in this order:

1. Registry status: `ComingSoon` and `Disabled` features are never usable.
2. Implementation: a registered feature the adapter does not implement →
   **Unsupported** ("Not implemented by the adapter").
3. Version: no adapter → **Unknown** ("not verified"); feature not declared or not
   verified → **Unsupported** with the reason.
4. Hosting mode: the deployment strategy must be available and give PlayVia
   runtime access (only **Test** hosting does today) → otherwise **Unavailable**.
5. Server state: provisioned runtime, and a running server for live features
   (metrics, player list, console, kick, messages, whitelist, operators) →
   otherwise **Unavailable** ("Start the server…").

Each `ServerFeatureDto` reports these facts separately: `implemented`,
`versionSupport` (`verified`, `unsupported`, `notDeclared`, `notVerified`),
`availability` and `reason`, plus `kind` and `displayOrder`.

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
   implemented (declaring `container-cli` fails: not registered);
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
| `MOTD`, `CUSTOM_SERVER_PROPERTIES`, `SERVER_PROPERTIES` | Decide whether the MOTD can be managed (see MOTD below). |

A PlayVia token in `TYPE` or `VERSION` makes the runtime unverifiable, so every
distribution- or version-dependent feature is unsupported. Other images can
verify only `player-count` (Server List Ping); console, layout and shutdown
behavior cannot be verified and are never claimed.

### Features

In registry order (`DisplayOrder`):

| Feature                 | Kind       | Source / requirement                                                       | Status |
| ----------------------- | ---------- | -------------------------------------------------------------------------- | ------ |
| `player-count`          | Query      | Server List Ping; needs a `minecraft-slp` monitor for the adapter's service | Implemented |
| `player-list`           | Query      | `list` through `rcon-cli`                                                  | Implemented |
| `tps`                   | Query      | `tick query` (1.20.3+): `min(target rate, 1000 / average tick ms)`         | Implemented |
| `mspt`                  | Query      | `tick query` average tick time (1.20.3+)                                   | Implemented |
| `loaded-entities`       | Query      | `execute if entity @e` through RCON (1.13+)                                | Implemented |
| `loaded-chunks`         | Query      | `paper chunkinfo` through RCON; **Paper only** (26.x verified)             | Implemented |
| `player-history`        | Query      | Periodic Server List Ping samples (section 6); needs `player-count`       | Implemented |
| `game-commands`         | Console    | `rcon-cli` console (section 13)                                            | Implemented |
| `player-kick`           | Management | `kick <player> [message]` through `rcon-cli`                               | Implemented |
| `server-password`       | Management | Minecraft: Java Edition has no join password                              | Registered, not implemented |
| `whitelist`             | Management | `whitelist list/add/remove/on/off` through `rcon-cli`                      | Implemented |
| `motd`                  | Management | The `motd` entry of `<data>/server.properties`, applied with a restart     | Implemented |
| `server-logs`           | Management | Container output of the itzg image (`docker compose logs`)                 | Implemented |
| `player-messages`       | Management | `say` (broadcast) and `tell` (private) through `rcon-cli`                  | Implemented |
| `max-players`           | Management | Read from server.properties at startup only                               | Registered, not implemented |
| `operators`             | Management | `op`/`deop` through `rcon-cli`; list from `<data>/ops.json` (itzg layout)  | Implemented |
| `world-management`      | Management | Single-folder worlds (not Paper/Purpur, which split dimensions)            | Implemented |
| `mod-management`        | Management | Fabric, Quilt, Forge or NeoForge on the itzg image                         | Implemented |
| `managed-configuration` | Management | itzg image applies its environment to `server.properties` on every start  | Implemented (edited on the Config tab) |
| `graceful-shutdown`     | Management | itzg image saves on a stop signal; countdown also needs `game-commands`   | Implemented (used by Stop/Restart) |

Player names (1–16 letters, digits, `_`) and messages (single line, at most 200
characters, no control or `§` formatting characters) are validated by the
adapter before a command is planned. Feedback is interpreted from vanilla
English messages (`Kicked …`, `No player was found`, `Nothing changed…`);
unrecognized or empty feedback is reported as "accepted without feedback"
rather than as success. `whitelist add` answers asynchronously (profile lookup),
so its feedback is usually empty.

Console output is parsed from the English vanilla feedback. Unrecognized output
yields an *unavailable* value with a message; nothing is estimated. The parsers
strip the ANSI sequences rcon-cli uses to render formatting codes.

### RCON metrics (verified against real runtimes)

All console features use RCON through the image's `rcon-cli` inside the game
container. The RCON password never passes through PlayVia: the itzg image
generates a random one per start unless the package sets it, writes it to
`server.properties` and rcon-cli's credential files, and the file manager
protects those (section 15). Outputs verified on 2026-10-29 with the itzg image:

| Runtime | `execute if entity @e` | `paper chunkinfo` |
| ------- | ---------------------- | ----------------- |
| Vanilla 1.21.1 | `Test passed, count: 9`; `Test failed` means 0 | `Unknown or incomplete command…`, so **unsupported** |
| Paper 26.3 | `Test passed. Count: 16` | Per world `Chunks in minecraft:overworld:` then `Total: N Inactive: … Full: … Block Ticking: … Entity Ticking: …`, plus `Chunks in all listed worlds:` (the value used) |
| Purpur 1.21.1 | not verified (the server crashed under the image's Java 25) | not claimed |

`loaded-chunks` verifies only for Paper on `latest` or 26.1+. A command the
runtime does not know is reported as *unsupported*, never as zero. rcon-cli
failures are classified from its error output (`authentication failed`,
`connection refused`, `i/o timeout`, missing rcon-cli) by
`IGameRuntimeAdapter.DescribeConsoleFailure`, and the messages say that the
feature requires RCON to be enabled and configured.

### MOTD

Neither Vanilla nor Paper has a command that changes the MOTD of a running
server, so `motd` uses the configuration file. The itzg image writes `MOTD` to
`server.properties` on every start when the environment sets it, and writes a
default only when it creates the file. Verification therefore records
`motdSource` in the normalized runtime: `file` (no `MOTD`; supported),
`environment` (fixed `MOTD`), `configurable` (`MOTD` is a PlayVia token; change
it on the Config tab) or `custom` (`CUSTOM_SERVER_PROPERTIES` or
`SERVER_PROPERTIES`). A change is an `UpdateMotd` operation: the optional
warning, the chosen stop, a rewrite of the `motd` line only (`PropertiesFile`
keeps comments, order, line endings and every other entry; non-ASCII is written
as `\uXXXX`), a read-back, the start, and confirmation through Server List Ping.
A server that still reports another MOTD fails the operation
(`motd_not_applied`); a stopped server is changed without starting it. Console
commands run as `rcon-cli -- <command>`: `--` ends rcon-cli's option parsing so
a command can never become `--host` or `--password` (verified against the real
image).

## 4. Details, statistics, administration and history API

All routes are under `api/my-servers/{serverId}` and are owner-scoped; another
user's server is reported exactly like a missing one (404).

| Route                                  | Purpose |
| -------------------------------------- | ------- |
| `GET details`                          | Server card, definition (official or community), adapter, game version (reported and declared), connection (IP, port, address or why not assigned), hosting (provider, region, instance, billing), every registry feature with its evaluation, runtime capabilities (`containerTerminal`, `resourceMetrics`), allowed actions, configuration revision, `RunningSince`. |
| `GET statistics`                       | Every `Query` feature in registry order with its live value (`state` per statistic: `available`, `notRunning`, `unsupported`, `unavailable`), `maximum` where the game reports one and `items` for lists. Cached per server for `MonitoringCacheDuration`. |
| `GET resources`                        | Latest CPU (% of one core) and memory (bytes, limit, percent) of the server's containers. |
| `GET metrics/history?metric=…&hours=24` | Recorded samples of `player-count`, `cpu-percent` or `memory-bytes` for 1–168 hours. |
| `POST players/kick`, `POST players/messages` | Kick (with message) and broadcast/private messages; rate limited like the console. |
| `GET/POST whitelist`, `GET/POST operators` | Lists and changes (`add`/`remove`/`enable`/`disable`, `grant`/`revoke`). |
| `GET logs?lines=200`                   | The last lines of the server log (sanitized). |
| `GET/PUT configuration`                | Definition configuration (section 7), the Config tab. |
| `POST restart`, `POST stop` (on My Servers) | Shutdown modes and countdown (section 5). |
| `POST operations/{operationId}/cancel` | Cancels a pending operation or a running countdown; a cancelled upload operation's stored upload is removed. |
| `GET api/my-servers/{serverId}/operations/{operationId}` | One operation's stage, steps and outcome, also after it finished, so a client can follow the operation its request started (mod and world requests use it). |
| `GET mods`, `POST mods/uploads`, `POST mods/activate`, `POST mods/deactivate`, `POST mods/delete` | Section 8. |
| `GET worlds`, `POST worlds/uploads`, `POST worlds/activate`, `POST worlds/delete` | Section 8. |
| `POST maintenance/start`, `POST maintenance/stop` | Maintenance mode (section 5). |
| `GET backups`                          | Mock backup records (section 9). |
| `GET/PUT motd`                         | Configured and live MOTD; a change starts an `UpdateMotd` operation with restart options. |
| `GET files`, `GET/PUT files/text`, `GET files/download`, `POST files/upload`, `POST files/directories`, `POST files/move`, `POST files/delete` | The file manager (section 15). |
| `GET terminal/session`, `GET console/session` (WebSocket) | Real-time sessions (section 13); not part of the OpenAPI operations. |

Reads of administration features (`whitelist`, `operators`, `logs`) return the
feature's availability with empty data instead of failing; every change
requires the feature (`feature_unavailable`, 409) and is audited by command name.

Console commands are validated server-side (`GameCommandPolicy`): one printable
line, at most 256 characters, starting with a command name; `stop`, `restart`,
`reload` and `end` are rejected so lifecycle changes go through tracked
operations. Output is stripped of formatting codes and control characters and
truncated to `MaxConsoleOutputCharacters`. The command name, user and server are
logged for audit.

## 5. Stop and restart

`POST stop` and `POST restart` accept `ServerShutdownRequest`
(`mode`: `graceful` | `immediate`, `warnPlayers`, `warningMessage`,
`idempotencyKey`). Changes that restart a running server (configuration, MOTD,
mod activation, world activation) accept the same choice as `restart`
(`ServerRestartOptions`) and run the countdown before anything changes. The
restart dialog offers **gracefully after a 5-minute warning** (with an optional
message), **gracefully now** (the default: no warning, not a kill) and
**force** as an explicit fallback:

- **Graceful** stops with `ServerLifecycle:GracefulStopTimeout` (60 s) so the game
  can save. Without a verified `graceful-shutdown` feature the UI says that saving
  is not verified.
- **Immediate** kills the containers; the UI warns about unsaved progress.
- **warnPlayers** (graceful only, needs verified `graceful-shutdown` and
  `game-commands`) broadcasts an in-game countdown of
  `ShutdownWarningDuration` (5 minutes) at 5, 4, 3, 2, 1 minutes, 30 and 10
  seconds, each followed by the owner's `warningMessage` (one line, at most 120
  characters, validated by the adapter). The backend owns the schedule:
  `ServerOperations.ScheduledFor` is persisted when the warning starts and shown
  with the remaining time, so the browser can close. The operation stays in the
  `warning_players` stage and polls for cancellation; a cancelled countdown
  finishes as `Cancelled` and leaves the server running. If the **first**
  warning cannot be delivered, nothing is stopped (`countdown_warning_failed`);
  later undelivered warnings become result notes. An API restart during a
  countdown is finished by the recovery job as interrupted.
- A graceful stop whose container exits with 137 (killed after the grace period)
  adds the note "did not shut down within N seconds and was forced to stop".
  Notes are part of the operation (`ServerOperationProgressDto.notes`), and
  `ServerCardDto.lastNotedOperation` keeps them visible after success.

Restart is stop, confirmed observation, start and readiness on the same pinned
version and volumes. Conflicting operations are rejected by
`ServerLifecyclePolicy` and the active-operation unique index (409
`operation_in_progress`); restart requires a running server.

### A server that stops while starting

Every start (Start, Restart, and the restart of a mod, world, MOTD or
configuration change) waits for readiness. When the game's container exits
instead (for example Fabric refusing to load a mod whose required mod is
missing), the runtime reports `ContainerFailureKind.Exited` at once instead of
waiting for `ReadinessTimeout`. The operation fails with `server_exited`
("The server stopped while starting (exit code N)"), and its issues carry the
last 15 meaningful lines of the service's log (`code: server_log`, sanitized,
stack frames and blank lines left out), which the UI shows as a log block.
When readiness gives up for another reason (for example a failing health
check), the pipeline inspects the runtime once more: if the game's container
has exited, the failure is reported the same way instead of as
`server_not_ready`.

### Maintenance mode

A stopped or failed server can run in maintenance mode
(`StartMaintenance`/`StopMaintenance` operations, `ServerInstance.MaintenanceSince`):
the main service's container starts as a one-off container
(`docker compose run --detach --no-deps --pull never --name <project>-maintenance
--entrypoint tail <service> -f /dev/null`) with the same volumes, without the
image's entrypoint (so without the game) and without published ports. The
game's runtime state stays stopped or failed. The Command Line CLI attaches to
that container (as the configured non-root terminal user); the file manager
works as on any stopped server. Starting the game removes the maintenance
container first (the game never runs next to it on the same storage); deleting
the server removes it before `compose down`. The image must provide `tail`.

`docker compose ps` lists one-off containers under their service's name, so the
runtime leaves them out of the service status (`com.docker.compose.oneoff=True`)
and looks up the service's own container by labels.

## 6. Metric history (player count, CPU, memory)

`ServerMetricSamplingJob` runs every minute (Hangfire `playvia:metric-sampling`,
`default` queue; it replaces the former `playvia:player-history` job, which is
removed on startup). Each run selects at most `MaxHistoryServersPerRun` (50)
running servers whose newest sample is older than `MetricSampleInterval`
(5 minutes), reads them once through the bounded monitoring service and writes
`ServerMetricSamples` rows only for actual observations:

- `cpu-percent` and `memory-bytes` from the runtime's `docker stats` (any server
  whose hosting mode gives runtime access; independent of the adapter);
- `player-count` only when the version verified `player-history`.

An unreachable server produces no sample. Samples older than `MetricRetention`
(7 days) are deleted in bounded batches. The Performance tab draws the previous
24 hours with gaps where no sample exists; nothing is interpolated or derived
from the current value.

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
`/data/unloaded_mods`, the active world folder, `/data/playvia_worlds`). Clients send
file or world names, which must be a single safe path segment
(`ServerContentNamePolicy`). File work uses fixed argument lists without a shell:
`docker cp` into the service container (works on stopped containers), and
`mkdir -p`, `mv -n -T`, `chown`, `find` through `docker compose exec` (running)
or a temporary `docker compose run --rm --no-deps --pull never --entrypoint …`
container of the same service and volumes (stopped).

| Operation          | Behavior |
| ------------------ | -------- |
| Mod upload         | Copies files into `unloaded_mods`, sets the file owner; rejected if any name already exists in either folder. No restart. The validation notes name the mods a Fabric mod requires (`depends`, other than Minecraft, Java and the loader) that the upload does not contain, because the loader does not start without them. |
| Staged mod or world delete | Requires `confirmDelete`. Removes only an item of the staging folder (`rm -f` for a mod, `rm -rf` for a world folder, fixed arguments); an active mod or the active world is refused. No restart. |
| Mod activate/deactivate | Moves one file between `unloaded_mods` and `mods` with `mv -n -T` (never overwrites), verifies the result, stops a running server before and starts it after. |
| World upload       | Copies the world to `playvia_worlds/<name>`; rejected if the name exists or is the active world. |
| World activate     | Requires `confirmReplace`. Checks every conflict first (the staged world exists, the name for the replaced world is free in `playvia_worlds`, the target folder is free), then stops the server, moves the active world to `playvia_worlds/<previousWorldName>` (its own name when omitted; kept, never deleted), moves the staged world into the data folder, sets the active world name (below), verifies, and starts the server again. Any failure undoes the steps in reverse order (configuration entry, new world, previous world). |

**World names.** Every world keeps the name it was uploaded with. Which folder
Minecraft loads is `level-name` in `server.properties`. The itzg image writes
that entry on every start only when the package sets `LEVEL` (verified in the
image's `start-setupServerProperties` and `property-definitions.json`);
otherwise the file, which lives on the data volume, keeps its value across
restarts and recreated containers. The adapter records this as
`levelSource` in the version's normalized configuration:

| `levelSource` | Active world folder | Switching |
| ------------- | ------------------- | --------- |
| `file` (no `LEVEL`, no custom `server.properties`) | The folder `level-name` names (`world` until the file sets one) | The world moves to `/data/<its name>` and only the `level-name` entry changes (the rest of the file is kept byte for byte). After a restart PlayVia checks that the file still names it. `GET worlds` returns `keepsWorldNames: true`. |
| `environment` (fixed `LEVEL`) | Always `/data/<LEVEL>` | The activated world is stored under that folder name; the operation result notes it. `keepsWorldNames: false`. |
| `custom`, or a version verified before `levelSource` existed | Always `/data/<LEVEL or world>` | As for `environment`. |

The development seeder verifies sample versions again from their stored
package whenever the stored normalization differs from what the current
adapter derives, so existing dev servers get `levelSource` without reseeding.

Upload directories are deleted when the operation finishes or fails, when a
pending upload operation is cancelled, and when an upload request fails or is
abandoned while its files are being stored.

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

`MyServersDetailsPage` loads `GET details` with the generated Orval hook and
always renders the same layout:

| Tab | Content |
| --- | ------- |
| **General** | Server Info (Name, Game, Version, Status, Created, Server Definition, Server Definition Version – links to the exact definition and `#version-<id>`), Connection (IP Address, Port, Address, Provider, Region) and Runtime (Players, Uptime, Instance, Monthly Cost) cards with every row always present, then the full-width **Live Game Statistics** card (`GET statistics`). |
| **Performance** | Current CPU and RAM (`GET resources`) and 24-hour charts of player count, CPU and RAM (`GET metrics/history`), each with a data table. |
| **Billing** | Backend billing information; no amount is shown unless billing exists. |
| **Backup** | Mock backup records, labelled as a mock. |
| **Config** | The definition version's configuration fields (`GET/PUT configuration`). |
| **Management** | Subtabs **Command Line CLI** (xterm.js terminal), **File Manager**, **Game Server Console** and **Managed Config** (one accordion per `Management` feature in registry order; usable features start expanded, others collapsed with the registry, implementation and version facts and the reason). |

Feature lists, order and support come from the backend; the frontend only maps
a usable feature key to its controls (`MyServersManagedConfigSection`). The
session frames are typed with the Orval-generated `ServerSessionClientMessage`
and `ServerSessionServerMessage`; `api/server-sessions.ts` holds the WebSocket
hook. REST polling uses `usePollingRefresh`; mods, worlds, files, the MOTD and
the log run container commands and are not auto-polled, and invalidation never
aborts a running request (`invalidateServerQueries` and the polling
`refreshServerQueries` both use `cancelRefetch: false`).
`hooks/use-restart-choice.ts` routes every change that restarts a running
server through `ShutdownDialog`.

The header has a small **Maintenance…** button on a stopped or failed server
(with a confirmation that explains it) and shows a **Maintenance mode** badge
and **End maintenance** while it is on; starting maintenance opens the Command
Line CLI.

Mod and world requests (uploads, activation, deactivation, deleting staged items) go through
`startContentTask` (`contexts/content-tasks-store.ts`), which keeps one request
per server outside the components, so its state survives switching tabs, and
refuses a second request while one is being sent. `ContentTaskStatus` shows it
from the click until the operation it started has finished:

1. **Uploading**: the real byte progress from Axios' `onUploadProgress`, with a
   Cancel button that aborts the request.
2. **Checking**: every byte arrived and the API is inspecting, extracting and
   validating the archive before it answers. This step has no measurable
   progress, so none is shown.
3. **Accepted**: the operation's persisted stages, polled every second from
   `GET operations/{operationId}` (`hooks/use-content-task.ts`) and shown with
   `ServerOperationProgress`.
4. **Outcome**: success (with the validation notes), the operation's error, the
   API's rejection, or the cancellation, each until dismissed.

The mod and world controls stay disabled until step 4, and the other content
section shows that a request of the server is in progress. When a world is
activated, the dialog asks for the name to keep the current world under in the
staging folder (prefilled with its own name; checked against the staged
worlds).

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
| `ServerLifecycle:MetricSampleInterval`    | 5 min   | Minimum time between samples per server. |
| `ServerLifecycle:ContentListingTimeout`   | 45 s    | Deadline of one mods/worlds listing request. |
| `ServerLifecycle:MaxLogLines`             | 500     | Lines one log request may return. |
| `ServerLifecycle:MetricRetention`         | 7 days  | Sample retention. |
| `ServerLifecycle:MaxHistoryServersPerRun` | 50      | Servers sampled per job run. |
| `ServerContent:*`                         | see section 8 | Upload limits. |
| `ServerSessions:TerminalShell` / `TerminalUser` | bash if present, otherwise `sh` / `1000:1000` | Container command line shell and its (non-root) user. |
| `ServerSessions:TerminalAuthorizationInterval` | 30 s | How often an open terminal re-checks ownership and runtime access. |
| `ContainerRuntime:DockerEngineEndpoint` | `DOCKER_HOST`, else `unix:///var/run/docker.sock` | Docker Engine API endpoint of terminal sessions (unix socket or plain TCP). |
| `ServerFiles:User` | `1000:1000` | User the file manager's commands run as. |
| `ServerFiles:MaxUploadBytes` / `MaxDownloadBytes` / `MaxTextBytes` / `MaxEntries` | 256 MiB / 512 MiB / 1 MiB / 2000 | File manager limits. |
| `ServerSessions:TerminalIdleTimeout` / `TerminalMaxDuration` | 15 min / 1 h | Terminal session limits. |
| `ServerSessions:TerminalReconnectGracePeriod` | 2 min | A disconnected terminal keeps running this long. |
| `ServerSessions:MaxTerminalSessionsPerUser` / `PerServer` | 4 / 2 | Concurrent terminals. |
| `ServerSessions:MaxInputCharacters`, `MaxTerminalInputsPerMinute`, `MaxConsoleCommandsPerMinute` | 4096, 3000, 30 | Input limits (a terminal sends every keystroke and resize). |
| `ServerSessions:ConsoleLogTailLines` / `ConsoleMaxDuration` | 50 / 2 h | Game console log replay and session length. |
| `ServerSessions:AllowedOrigins`           | none (dev: Vite) | Extra origins allowed to open sessions. |

## 13. Real-time sessions

REST is the control plane; the two consoles are persistent WebSocket sessions
(JSON text frames, `ServerSessionClientMessage` from the browser,
`ServerSessionServerMessage` from the server). Both endpoints require the
session cookie, accept only the API's own origin or `ServerSessions:AllowedOrigins`
(cross-site WebSocket hijacking protection), resolve the server from the
signed-in owner, and are proxied by Vite (`ws: true`) and Nginx (upgrade headers).

**Command Line CLI** (`terminal/session[?sessionId=…&columns=…&rows=…]`): a
platform capability, not an adapter feature, and a real terminal. The Test
strategy resolves the server's main running container (the readiness service,
otherwise the first running service) with `docker compose ps`; the runtime
then creates a Docker exec instance **with a TTY** through the Docker Engine API
(`DockerEngineClient`: `POST /containers/{id}/exec`, a hijacked
`POST /exec/{id}/start`, `POST /exec/{id}/resize`), because the CLI cannot
allocate a pseudo-terminal without a terminal on the PlayVia host. Clients
never choose a container, user or command; the shell, its non-root user and
`TERM=xterm-256color` come from configuration. The container is the hardened
Compose service (no privileged mode, host namespaces, devices, Docker socket or
host bind mounts; `no-new-privileges`, memory and PID limits); only the API
process talks to the Docker socket. `input` frames carry keystrokes (control
keys included) to the PTY, `resize` frames (`columns`, `rows`, validated
2–500 × 1–200) change its window size, and the raw terminal stream (UTF-8
decoded across chunks, control sequences intact) streams back as `output`
frames for xterm.js. Every exec gets a random `PLAYVIA_TERMINAL_SESSION` marker;
ending a session closes the connection and runs a fixed cleanup script, as the
same user, that hangs up and then kills every process carrying the marker
(Docker keeps exec processes after their client disconnects). A dropped
connection leaves the shell running for the reconnect grace period;
reconnecting replays the last 64 KiB. Sessions end on exit, `terminate`, idle
timeout, maximum duration, an expired grace period or a failed periodic
re-authorization. Exit codes 126/127 right after start are reported as "this
image has no usable shell". Verified with real containers: `stty size` follows
resizes, Ctrl+C interrupts, `read` prompts work, `nano` edits files, and
background jobs are removed when the session ends.

**Game Server Console** (`console/session`): requires the `game-commands`
feature (registry, implementation, verified declaration, hosting mode, running
server). Each `command` frame is validated by `GameCommandPolicy` and the
adapter, re-authorized, rate limited per user and run through `rcon-cli`; the
response is a `result` frame (or an `error` frame with the code). When
`server-logs` is verified, new log lines stream as `log` frames. The frontend
reconnects with backoff after an unexpected disconnect.

## 14. Process cancellation and content listings

Listing mods or worlds runs `docker compose ps` and then `exec` (running) or a
temporary `docker compose run --rm` container (stopped). A browser that aborted
such a request (tab switch, React strict-mode remount, a superseding refetch)
cancelled the request token, so `ProcessRunner` killed the Docker CLI and threw
`TaskCanceledException` from `WaitForExitAsync`. The kill did not wait for the
process tree, left the output readers running, and a killed `run --rm` CLI left
its temporary container behind.

Now:

- `ProcessRunner` distinguishes caller cancellation (kills the tree, waits for
  it, throws `OperationCanceledException` for the caller's token) from its own
  timeout (kills, waits, returns `TimedOut` with the output read so far);
- utility containers are named, and the runtime removes them with
  `docker rm --force` (never bound to the cancelled token) after a timeout or
  cancellation;
- a listing has one deadline (`ContentListingTimeout`); expiry becomes a clear
  "took too long" listing error, while genuine caller cancellation still
  propagates (HTTP 499);
- the frontend no longer aborts in-flight requests when it invalidates or
  polls queries.

### Expected outcomes at the controller boundary

Two outcomes of an owner's request are expected rather than faults: a
rejection (`ServerRequestException`: 400, 404, 409, 503) and a request the
client abandoned (its `RequestAborted` token was cancelled, so EF Core, Npgsql
or a process throws `OperationCanceledException`). The controllers of
`api/my-servers` derive from `OwnerControllerBase`, whose `RunAsync`,
`AcceptAsync` and `RespondAsync` turn both into responses (problem details with
`errorCode` and `issues`, or 499) inside application code. Before, they reached
ASP.NET Core's exception handler middleware, which is correct in production but
made a debugger with "Just My Code" stop on each one as a *user-unhandled*
exception. The mapping is shared (`ServerRequestProblems`), so
`ServerRequestExceptionHandler` and `RequestAbortedExceptionHandler` answer
identically for any other path. A cancellation the client did not cause (for
example an internal timeout) and every other exception still propagate, are
logged as errors and become a 500.

## 15. File manager

`MyServersFileManagerSection` is an SFTP-like client of the server's
persistent storage: a lazily loaded folder tree, the folder listing (name,
type, size, modification time), uploads and downloads with progress, new
folders, rename and move (never overwriting), delete with confirmation (folders
recursively) and a text editor for UTF-8 files up to `MaxTextBytes`. Maintained
npm file-manager packages were reviewed (`chonky`: unmaintained, MUI 4 and
React 17; `@cubone/react-file-manager`: needs the whole tree in memory and posts
uploads itself; SVAR File Manager: ten packages with its own theme and data
store); none fits a lazily listed container filesystem behind PlayVia's
authenticated API, so the UI uses PlayVia's components.

`ServerFileService` works like this:

- **Roots** are the named volumes of the main container
  (`IContainerRuntime.ListVolumeMountsAsync`: only this deployment's volumes,
  never bind mounts), identified by their package name (for example
  `minecraft-data` at `/data`). Files elsewhere in the container come from its
  image and are not shown.
- **Paths** are root-relative and validated by `ServerFilePathPolicy` (no
  absolute paths, `.` or `..`, empty segments, backslashes, control or format
  characters; bounded length and depth) before anything runs.
- **Commands** are one fixed POSIX script (`ServerFileScript`) run through
  `sh -c` with every value as a positional argument, in the running container
  or a temporary container of the stopped service, **as `ServerFiles:User`**
  (the terminal's unprivileged user), so the file manager can never do more
  than the terminal. Every directory is resolved to its physical path
  (`cd -P`, `pwd -P`) and must stay inside the physical root; final components
  that are symbolic links are never followed for reads or writes. Writes go to
  a temporary file and are renamed into place. GNU `find -printf` is used when
  available, otherwise a BusyBox `stat` fallback (verified on `busybox:latest`).
- **Credentials**: the adapter names protected files (`IGameFileAdapter`). For
  the itzg image, `.rcon-cli.env` and `.rcon-cli.yaml` cannot be opened, moved
  or deleted, and `server.properties` is shown and downloaded with
  `rcon.password` replaced by `********`; saving keeps the stored password where
  the placeholder is left. The container command line, a shell in the owner's
  own container, can still read them.
- **Consistency**: text saves carry the version (SHA-256) that was opened and
  fail with `file_changed` if the file changed; changes are refused while a
  lifecycle operation runs (`operation_in_progress`); uploads are streamed into
  the container and their size is verified.
- **Limits**: uploads `MaxUploadBytes` (request limit 2 GiB), downloads
  `MaxDownloadBytes` (the browser holds a download in memory), text
  `MaxTextBytes`, listings `MaxEntries` (reported as truncated).

## 16. Development samples

`DevelopmentSampleDataSeeder` creates four versions through the upload pipeline:
`0.1.0-dev` (Vanilla), `0.2.0-dev` (Vanilla with the administration features
and `motd`), `0.2.0-dev-fabric` (Fabric on the latest release) and
`0.3.0-dev-paper` (the latest Paper, with `loaded-chunks`, `loaded-entities`
and `motd`). Versions are immutable: a changed sample package is published as
a new version (the Fabric sample on 1.21.1 was `0.1.0-dev-fabric`, which an
existing development database keeps until `--reseed-dev-data` recreates the
samples, deleting servers created from them). An existing sample version whose
stored verification is outdated is verified again from its stored package. `DockerMinecraftIntegrationTests` (opt-in with
`PLAYVIA_RUN_MINECRAFT_TESTS=1`) runs the Paper sample on the real image:
metrics, `nano` in the terminal, the file manager, a MOTD change confirmed by
Server List Ping, and the warned and immediate graceful restarts.
