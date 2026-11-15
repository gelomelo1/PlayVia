import { useState } from 'react'
import {
  postApiMyServersServerIdModsActivate,
  postApiMyServersServerIdModsDeactivate,
  postApiMyServersServerIdModsDelete,
  postApiMyServersServerIdModsUploads,
  useGetApiMyServersServerIdMods,
} from '../../api/generated/server-management/server-management'
import type {
  ServerContentItemDto,
  ServerDetailsDto,
} from '../../api/generated/models'
import { startContentTask } from '../../contexts/content-tasks-store'
import { useContentTask } from '../../hooks/use-content-task'
import { createIdempotencyKey } from '../../utils/api-problem'
import { formatBytes, formatDateTime } from '../../utils/format'
import { useRestartChoice } from '../../hooks/use-restart-choice'
import { BackupDecisionDialog } from './BackupDecisionDialog'
import { ContentTaskStatus } from './ContentTaskStatus'
import { DeleteStagedDialog } from './DeleteStagedDialog'
import { ContentUploadForm } from './ContentUploadForm'
import { FeatureNotice } from './FeatureNotice'
import { ShutdownDialog } from './ShutdownDialog'

type Change = { name: string; activate: boolean }

function ModList({
  title,
  items,
  empty,
  actionLabel,
  disabled,
  onAction,
  onDelete,
}: {
  title: string
  items: ServerContentItemDto[]
  empty: string
  actionLabel: string
  disabled: boolean
  onAction: (name: string) => void
  /** Staged items can be deleted. */
  onDelete?: (name: string) => void
}) {
  return (
    <div className="rounded-lg border border-border bg-card p-4">
      <h3 className="mb-2 text-sm font-semibold text-foreground">
        {title}{' '}
        <span className="font-normal text-muted-foreground">
          ({items.length})
        </span>
      </h3>
      {items.length === 0 ? (
        <p className="text-sm text-muted-foreground">{empty}</p>
      ) : (
        <ul className="divide-y divide-border/60">
          {items.map((item) => (
            <li key={item.name} className="flex items-center gap-3 py-2">
              <div className="min-w-0 flex-1">
                <p className="truncate font-mono text-sm text-foreground">
                  {item.name}
                </p>
                <p className="text-xs text-muted-foreground">
                  {item.sizeBytes !== null ? formatBytes(item.sizeBytes) : ''}
                  {item.modifiedAt
                    ? ` · ${formatDateTime(item.modifiedAt)}`
                    : ''}
                </p>
              </div>
              <button
                type="button"
                disabled={disabled}
                onClick={() => onAction(item.name)}
                className="rounded-md border border-border bg-secondary px-3 py-1 text-xs font-semibold text-secondary-foreground hover:text-foreground disabled:opacity-50"
              >
                {actionLabel}
              </button>
              {onDelete && (
                <button
                  type="button"
                  disabled={disabled}
                  onClick={() => onDelete(item.name)}
                  aria-label={`Delete ${item.name}`}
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
  )
}

export function MyServersModsSection({
  details,
}: {
  details: ServerDetailsDto
}) {
  const serverId = details.server.id
  const mods = useGetApiMyServersServerIdMods(serverId, {
    query: { staleTime: 0, retry: false },
  })
  const content = useContentTask(serverId)
  const [change, setChange] = useState<Change | null>(null)
  const [deleting, setDeleting] = useState<string | null>(null)
  const restart = useRestartChoice()
  const data = mods.data
  const available = data?.feature.availability === 'available'
  const busy = details.server.currentOperation !== null || content.active

  if (mods.isPending) {
    return (
      <div
        className="h-48 animate-pulse rounded-lg border border-border bg-card"
        role="status"
        aria-label="Loading mods"
      />
    )
  }
  if (!data) {
    return (
      <p className="text-sm text-status-error">
        The mods could not be loaded. Try the refresh button.
      </p>
    )
  }

  return (
    <div className="space-y-4">
      <FeatureNotice feature={data.feature} />
      {data.listingError && (
        <p className="text-sm text-status-error">{data.listingError}</p>
      )}
      <ContentTaskStatus serverId={serverId} kind="mods" />
      {available && (
        <p className="text-xs text-muted-foreground">
          Uploads are staged in{' '}
          <code className="font-mono">{data.stagedDirectory}</code> and are
          loaded only after you activate them; activating or deactivating
          restarts a running server. Passing the checks does not guarantee that
          a mod is compatible or safe.
        </p>
      )}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        <ModList
          title="Active mods"
          items={data.active}
          empty="No mods are active."
          actionLabel="Deactivate…"
          disabled={!available || busy}
          onAction={(name) => setChange({ name, activate: false })}
        />
        <ModList
          title="Staged mods"
          items={data.staged}
          empty="No mods are staged."
          actionLabel="Activate…"
          disabled={!available || busy}
          onAction={(name) => setChange({ name, activate: true })}
          onDelete={setDeleting}
        />
      </div>
      <div className="rounded-lg border border-border bg-card p-4">
        <ContentUploadForm
          label="Upload mods"
          hint={data.uploadHint}
          limits={data.limits}
          disabled={!available}
          busy={busy}
          onUpload={(file) =>
            startContentTask(serverId, {
              kind: 'mods',
              title: `Uploading ${file.name}`,
              fileName: file.name,
              successMessage: `The mods in ${file.name} were uploaded, validated and staged. Activate them to load them.`,
              failure: 'The upload was rejected.',
              send: ({ signal, onUploadProgress }) =>
                postApiMyServersServerIdModsUploads(
                  serverId,
                  { file },
                  { onUploadProgress },
                  signal,
                ).then((accepted) => ({
                  operationId: accepted.operation.operationId,
                  notes: [
                    `Validated: ${accepted.files.map((item) => item.details ?? item.name).join(', ')}.`,
                    ...accepted.notes,
                  ],
                })),
            })
          }
        />
      </div>

      <BackupDecisionDialog
        open={change !== null}
        title={
          change
            ? `${change.activate ? 'Activate' : 'Deactivate'} ${change.name}?`
            : ''
        }
        consequences={
          change?.activate
            ? `${change.name} is moved into the active mods folder. A running server is stopped and started again; mods can change or corrupt world data.`
            : `${change?.name ?? ''} is moved back to the staging folder. A running server is stopped and started again; worlds that rely on the mod may lose its content.`
        }
        confirmLabel={change?.activate ? 'Activate' : 'Deactivate'}
        busy={busy}
        onClose={() => setChange(null)}
        onConfirm={(backup) => {
          if (!change) return
          setChange(null)
          restart.request(
            details.server.runtimeState === 'running',
            `The server is running, so it is restarted to ${change.activate ? 'load' : 'unload'} ${change.name}. Choose how.`,
            (restartOptions) => {
              const request = {
                fileName: change.name,
                backup,
                idempotencyKey: createIdempotencyKey(),
                restart: restartOptions,
              }
              const send = change.activate
                ? postApiMyServersServerIdModsActivate
                : postApiMyServersServerIdModsDeactivate
              startContentTask(serverId, {
                kind: 'mods',
                title: `${change.activate ? 'Activating' : 'Deactivating'} ${change.name}`,
                successMessage: change.activate
                  ? `${change.name} is now an active mod.`
                  : `${change.name} was moved back to the staging folder.`,
                failure: 'The change was rejected.',
                send: ({ signal }) =>
                  send(serverId, request, undefined, signal),
              })
            },
          )
        }}
      />
      <DeleteStagedDialog
        name={deleting}
        what="mod"
        busy={busy}
        onClose={() => setDeleting(null)}
        onConfirm={(name) => {
          setDeleting(null)
          startContentTask(serverId, {
            kind: 'mods',
            title: `Deleting ${name}`,
            successMessage: `${name} was deleted from the staging folder.`,
            failure: 'The mod could not be deleted.',
            send: ({ signal }) =>
              postApiMyServersServerIdModsDelete(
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
