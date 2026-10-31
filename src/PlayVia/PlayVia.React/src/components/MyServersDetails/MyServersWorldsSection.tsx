import { useState } from 'react'
import {
  postApiMyServersServerIdWorldsActivate,
  postApiMyServersServerIdWorldsDelete,
  postApiMyServersServerIdWorldsUploads,
  useGetApiMyServersServerIdWorlds,
} from '../../api/generated/server-management/server-management'
import type {
  BackupDecision,
  ServerDetailsDto,
} from '../../api/generated/models'
import { startContentTask } from '../../contexts/content-tasks-store'
import { useContentTask } from '../../hooks/use-content-task'
import { createIdempotencyKey } from '../../utils/api-problem'
import { formatDateTime } from '../../utils/format'
import { useRestartChoice } from '../../hooks/use-restart-choice'
import { BackupDecisionDialog } from './BackupDecisionDialog'
import { ContentTaskStatus } from './ContentTaskStatus'
import { DeleteStagedDialog } from './DeleteStagedDialog'
import { ShutdownDialog } from './ShutdownDialog'
import { ContentUploadForm } from './ContentUploadForm'
import { FeatureNotice } from './FeatureNotice'

const WORLD_NAME = /^[A-Za-z0-9][A-Za-z0-9_-]{0,47}$/

export function MyServersWorldsSection({
  details,
}: {
  details: ServerDetailsDto
}) {
  const serverId = details.server.id
  const worlds = useGetApiMyServersServerIdWorlds(serverId, {
    query: { staleTime: 0, retry: false },
  })
  const content = useContentTask(serverId)
  const [name, setName] = useState('')
  const [switching, setSwitching] = useState<string | null>(null)
  const [keepAs, setKeepAs] = useState('')
  const [deleting, setDeleting] = useState<string | null>(null)
  const restart = useRestartChoice()
  const data = worlds.data
  const available = data?.feature.availability === 'available'
  const busy = details.server.currentOperation !== null || content.active
  const nameValid = WORLD_NAME.test(name) && name !== data?.activeWorld
  const activeWorld = data?.worlds.find((world) => world.isActive) ?? null
  const stagedNames = (data?.worlds ?? [])
    .filter((world) => !world.isActive)
    .map((world) => world.name)
  const keepAsProblem = !activeWorld
    ? null
    : !WORLD_NAME.test(keepAs)
      ? "Use 1-48 letters, digits, '_' or '-', starting with a letter or digit."
      : keepAs === switching
        ? 'Choose a name other than the world that replaces it.'
        : stagedNames.includes(keepAs)
          ? `The staging folder already contains "${keepAs}".`
          : null

  if (worlds.isPending) {
    return (
      <div
        className="h-48 animate-pulse rounded-lg border border-border bg-card"
        role="status"
        aria-label="Loading worlds"
      />
    )
  }
  if (!data) {
    return (
      <p className="text-sm text-status-error">
        The worlds could not be loaded. Try the refresh button.
      </p>
    )
  }

  const activate = (
    target: string,
    previousWorldName: string | null,
    backup: BackupDecision,
  ) =>
    restart.request(
      details.server.runtimeState === 'running',
      `The server is running, so it is restarted to switch to the world "${target}". Choose how.`,
      (restartOptions) =>
        void startContentTask(serverId, {
          kind: 'worlds',
          title: `Making "${target}" the active world`,
          successMessage: `"${target}" is now the active world.${
            previousWorldName
              ? ` The previous world is kept as "${previousWorldName}" in the staging folder.`
              : ''
          }`,
          failure: 'The world change was rejected.',
          send: ({ signal }) =>
            postApiMyServersServerIdWorldsActivate(
              serverId,
              {
                name: target,
                confirmReplace: true,
                backup,
                idempotencyKey: createIdempotencyKey(),
                restart: restartOptions,
                previousWorldName,
              },
              undefined,
              signal,
            ),
        }),
    )

  return (
    <div className="space-y-4">
      <FeatureNotice feature={data.feature} />
      {data.listingError && (
        <p className="text-sm text-status-error">{data.listingError}</p>
      )}
      <ContentTaskStatus serverId={serverId} kind="worlds" />
      <div className="rounded-lg border border-border bg-card p-4">
        <h3 className="mb-2 text-sm font-semibold text-foreground">Worlds</h3>
        {data.worlds.length === 0 ? (
          <p className="text-sm text-muted-foreground">
            {available
              ? 'No worlds were found yet. The server creates its world on its first start.'
              : 'Worlds cannot be listed for this server.'}
          </p>
        ) : (
          <ul className="divide-y divide-border/60">
            {data.worlds.map((world) => (
              <li
                key={`${world.name}-${world.isActive}`}
                className="flex items-center gap-3 py-2"
              >
                <div className="min-w-0 flex-1">
                  <p className="truncate font-mono text-sm text-foreground">
                    {world.name}
                    {world.isActive && (
                      <span className="ml-2 rounded bg-status-running/15 px-1.5 py-0.5 font-sans text-[11px] text-status-running">
                        Active
                      </span>
                    )}
                  </p>
                  {world.modifiedAt && (
                    <p className="text-xs text-muted-foreground">
                      Last changed {formatDateTime(world.modifiedAt)}
                    </p>
                  )}
                </div>
                {!world.isActive && (
                  <button
                    type="button"
                    disabled={
                      !available || busy || !WORLD_NAME.test(world.name)
                    }
                    onClick={() => {
                      setKeepAs(data.activeWorld ?? '')
                      setSwitching(world.name)
                    }}
                    className="rounded-md border border-border bg-secondary px-3 py-1 text-xs font-semibold text-secondary-foreground hover:text-foreground disabled:opacity-50"
                  >
                    Make active…
                  </button>
                )}
                {!world.isActive && (
                  <button
                    type="button"
                    disabled={
                      !available || busy || !WORLD_NAME.test(world.name)
                    }
                    onClick={() => setDeleting(world.name)}
                    aria-label={`Delete ${world.name}`}
                    className="rounded-md border border-red-500/30 bg-red-500/10 px-3 py-1 text-xs font-semibold text-red-400 hover:bg-red-500/20 disabled:opacity-50"
                  >
                    Delete…
                  </button>
                )}
              </li>
            ))}
          </ul>
        )}
      </div>
      <div className="rounded-lg border border-border bg-card p-4">
        <ContentUploadForm
          label="Upload a world (ZIP with level.dat at the root or in one folder)"
          limits={data.limits}
          disabled={!available}
          busy={busy}
          canSubmit={nameValid}
          onUpload={(file) => {
            const world = name
            const started = startContentTask(serverId, {
              kind: 'worlds',
              title: `Uploading "${world}" (${file.name})`,
              fileName: file.name,
              successMessage: `The world "${world}" was uploaded, validated and staged. Make it active to use it.`,
              failure: 'The upload was rejected.',
              send: ({ signal, onUploadProgress }) =>
                postApiMyServersServerIdWorldsUploads(
                  serverId,
                  { file, name: world },
                  { onUploadProgress },
                  signal,
                ).then((accepted) => ({
                  operationId: accepted.operation.operationId,
                  notes: accepted.notes,
                })),
            })
            if (started) setName('')
            return started
          }}
        >
          <label className="block text-sm">
            <span className="mb-1 block font-medium text-foreground">
              World name
            </span>
            <input
              value={name}
              disabled={!available}
              maxLength={48}
              onChange={(event) => setName(event.target.value)}
              placeholder="castle"
              className="w-full max-w-xs rounded-md border border-border bg-secondary px-3 py-2 font-mono text-sm text-foreground disabled:opacity-50"
            />
            {name !== '' && !nameValid && (
              <span className="mt-1 block text-xs text-status-error">
                Use letters, digits, '_' or '-', and a name different from the
                active world.
              </span>
            )}
          </label>
        </ContentUploadForm>
      </div>

      <BackupDecisionDialog
        open={switching !== null}
        title={`Make ${switching ?? ''} the active world?`}
        consequences={`${
          data.keepsWorldNames
            ? `"${switching ?? ''}" becomes the active world under its own name.`
            : `This server's package fixes the world folder name, so "${switching ?? ''}" is stored as "${data.activeWorld ?? 'world'}" while it is active.`
        }${
          activeWorld
            ? ` The current world "${activeWorld.name}" is moved to the staging folder under the name below (kept, not deleted).`
            : ''
        } A running server is stopped first and started again afterwards.`}
        confirmLabel="Replace the active world"
        busy={busy}
        canConfirm={keepAsProblem === null}
        onClose={() => setSwitching(null)}
        onConfirm={(backup) => {
          const target = switching
          setSwitching(null)
          if (!target) return
          activate(target, activeWorld ? keepAs : null, backup)
        }}
      >
        {activeWorld && (
          <label className="block">
            <span className="mb-1 block font-medium text-foreground">
              Keep the current world as
            </span>
            <input
              value={keepAs}
              maxLength={48}
              spellCheck={false}
              onChange={(event) => setKeepAs(event.target.value)}
              className="w-full max-w-xs rounded-md border border-border bg-secondary px-3 py-2 font-mono text-sm text-foreground"
            />
            {keepAsProblem && (
              <span className="mt-1 block text-xs text-status-error">
                {keepAsProblem}
              </span>
            )}
          </label>
        )}
      </BackupDecisionDialog>
      <DeleteStagedDialog
        name={deleting}
        what="world"
        busy={busy}
        onClose={() => setDeleting(null)}
        onConfirm={(name) => {
          setDeleting(null)
          startContentTask(serverId, {
            kind: 'worlds',
            title: `Deleting the world "${name}"`,
            successMessage: `The world "${name}" was deleted from the staging folder.`,
            failure: 'The world could not be deleted.',
            send: ({ signal }) =>
              postApiMyServersServerIdWorldsDelete(
                serverId,
                {
                  name,
                  confirmDelete: true,
                  idempotencyKey: createIdempotencyKey(),
                },
                undefined,
                signal,
              ),
          })
        }}
      />
      <ShutdownDialog
        kind={restart.pending ? 'restart' : null}
        serverName={details.server.name}
        actions={details.actions}
        purpose={restart.pending?.purpose}
        busy={busy}
        onConfirm={restart.confirm}
        onClose={restart.close}
      />
    </div>
  )
}
