import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import {
  useGetApiMyServersServerIdWorlds,
  usePostApiMyServersServerIdWorldsActivate,
  usePostApiMyServersServerIdWorldsUploads,
} from '../../api/generated/server-management/server-management'
import type { ServerDetailsDto } from '../../api/generated/models'
import type { DetailsNotice } from '../../pages/MyServersDetailsPage'
import { createIdempotencyKey } from '../../utils/api-problem'
import { formatDateTime } from '../../utils/format'
import { invalidateServerQueries } from '../../utils/server-queries'
import { BackupDecisionDialog } from './BackupDecisionDialog'
import { ContentUploadForm } from './ContentUploadForm'
import { describeProblem } from '../../utils/server-content'
import { FeatureNotice } from './FeatureNotice'

const WORLD_NAME = /^[A-Za-z0-9][A-Za-z0-9_-]{0,47}$/

export function MyServersWorldsSection({
  details,
  onNotice,
}: {
  details: ServerDetailsDto
  onNotice: (notice: DetailsNotice) => void
}) {
  const serverId = details.server.id
  const queryClient = useQueryClient()
  const worlds = useGetApiMyServersServerIdWorlds(serverId, {
    query: { staleTime: 0, retry: false },
  })
  const upload = usePostApiMyServersServerIdWorldsUploads()
  const activate = usePostApiMyServersServerIdWorldsActivate()
  const [name, setName] = useState('')
  const [switching, setSwitching] = useState<string | null>(null)
  const data = worlds.data
  const available = data?.feature.availability === 'available'
  const busy =
    details.server.currentOperation !== null ||
    upload.isPending ||
    activate.isPending
  const nameValid = WORLD_NAME.test(name) && name !== data?.activeWorld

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

  return (
    <div className="space-y-4">
      <FeatureNotice feature={data.feature} />
      {data.listingError && (
        <p className="text-sm text-status-error">{data.listingError}</p>
      )}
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
                    onClick={() => setSwitching(world.name)}
                    className="rounded-md border border-border bg-secondary px-3 py-1 text-xs font-semibold text-secondary-foreground hover:text-foreground disabled:opacity-50"
                  >
                    Make active…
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
          busy={upload.isPending}
          canSubmit={nameValid}
          onUpload={(file) =>
            run(
              async () => {
                await upload.mutateAsync({ serverId, data: { file, name } })
                setName('')
              },
              `The world "${name}" was validated and is being staged. It does not replace the active world until you make it active.`,
              'The upload was rejected',
            )
          }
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
        consequences={`The current world "${data.activeWorld ?? 'world'}" is moved to the staging folder (it is kept, not deleted) and "${switching ?? ''}" replaces it. A running server is stopped first and started again afterwards.`}
        confirmLabel="Replace the active world"
        busy={busy}
        onClose={() => setSwitching(null)}
        onConfirm={(backup) => {
          const target = switching
          setSwitching(null)
          if (!target) return
          void run(
            () =>
              activate.mutateAsync({
                serverId,
                data: {
                  name: target,
                  confirmReplace: true,
                  backup,
                  idempotencyKey: createIdempotencyKey(),
                },
              }),
            `Switching to "${target}" was accepted; its progress is shown above.`,
            'The world change was rejected',
          )
        }}
      />
    </div>
  )
}
