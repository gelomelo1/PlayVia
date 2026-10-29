import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import {
  useGetApiMyServersServerIdMods,
  usePostApiMyServersServerIdModsActivate,
  usePostApiMyServersServerIdModsDeactivate,
  usePostApiMyServersServerIdModsUploads,
} from '../../api/generated/server-management/server-management'
import type {
  ServerContentItemDto,
  ServerDetailsDto,
} from '../../api/generated/models'
import type { DetailsNotice } from '../../pages/MyServersDetailsPage'
import { createIdempotencyKey } from '../../utils/api-problem'
import { formatBytes, formatDateTime } from '../../utils/format'
import { invalidateServerQueries } from '../../utils/server-queries'
import { BackupDecisionDialog } from './BackupDecisionDialog'
import { ContentUploadForm } from './ContentUploadForm'
import { describeProblem } from '../../utils/server-content'
import { FeatureNotice } from './FeatureNotice'

type Change = { name: string; activate: boolean }

function ModList({
  title,
  items,
  empty,
  actionLabel,
  disabled,
  onAction,
}: {
  title: string
  items: ServerContentItemDto[]
  empty: string
  actionLabel: string
  disabled: boolean
  onAction: (name: string) => void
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
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

export function MyServersModsSection({
  details,
  onNotice,
}: {
  details: ServerDetailsDto
  onNotice: (notice: DetailsNotice) => void
}) {
  const serverId = details.server.id
  const queryClient = useQueryClient()
  const mods = useGetApiMyServersServerIdMods(serverId, {
    query: { staleTime: 0, retry: false },
  })
  const upload = usePostApiMyServersServerIdModsUploads()
  const activate = usePostApiMyServersServerIdModsActivate()
  const deactivate = usePostApiMyServersServerIdModsDeactivate()
  const [change, setChange] = useState<Change | null>(null)
  const data = mods.data
  const available = data?.feature.availability === 'available'
  const busy =
    details.server.currentOperation !== null ||
    upload.isPending ||
    activate.isPending ||
    deactivate.isPending

  const run = async (
    action: () => Promise<unknown>,
    success: string,
    failure: string,
  ) => {
    try {
      await action()
      onNotice({ tone: 'success', message: success })
    } catch (error) {
      onNotice({ tone: 'error', message: describeProblem(error, failure) })
    } finally {
      await invalidateServerQueries(queryClient, serverId)
    }
  }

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
      {available && (
        <p className="text-xs text-muted-foreground">
          Uploads are staged in{' '}
          <code className="font-mono">{data.stagedDirectory}</code> and are
          loaded only after you activate them; activating or deactivating
          restarts a running server. A matching mod loader does not guarantee
          that a mod is compatible or safe.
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
        />
      </div>
      <div className="rounded-lg border border-border bg-card p-4">
        <ContentUploadForm
          label="Upload mods (a ZIP of .jar files)"
          limits={data.limits}
          disabled={!available}
          busy={upload.isPending}
          onUpload={(file) =>
            run(
              async () => {
                const accepted = await upload.mutateAsync({
                  serverId,
                  data: { file },
                })
                const notes = accepted.notes.join(' ')
                onNotice({
                  tone: 'success',
                  message: `${accepted.files.map((item) => item.details ?? item.name).join(', ')} validated; staging started. ${notes}`,
                })
              },
              'The mods were validated and are being staged.',
              'The upload was rejected',
            )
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
          const data = {
            fileName: change.name,
            backup,
            idempotencyKey: createIdempotencyKey(),
          }
          void run(
            () =>
              (change.activate ? activate : deactivate).mutateAsync({
                serverId,
                data,
              }),
            `The ${change.activate ? 'activation' : 'deactivation'} of ${change.name} was accepted; its progress is shown above.`,
            'The change was rejected',
          )
        }}
      />
    </div>
  )
}
