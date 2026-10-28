import { useGetApiMyServersServerIdBackups } from '../../api/generated/server-management/server-management'
import { formatDateTime } from '../../utils/format'
import { InlineAlert } from '../Common/InlineAlert'

/** Backups are mocked: records only; no data is stored and nothing can be restored. */
export function MyServersBackupsSection({ serverId }: { serverId: string }) {
  const backups = useGetApiMyServersServerIdBackups(serverId, {
    query: { staleTime: 0 },
  })
  const data = backups.data

  if (backups.isPending) {
    return (
      <div
        className="h-32 animate-pulse rounded-lg border border-border bg-card"
        role="status"
        aria-label="Loading backups"
      />
    )
  }
  if (!data) {
    return (
      <p className="text-sm text-status-error">
        The backup records could not be loaded.
      </p>
    )
  }

  return (
    <div className="space-y-4">
      {data.isMock && (
        <InlineAlert tone="info" title="Backups are a mock">
          {data.notice}
        </InlineAlert>
      )}
      <div className="rounded-lg border border-border bg-card p-4">
        <h3 className="mb-2 text-sm font-semibold text-foreground">
          Backup requests
        </h3>
        {data.backups.length === 0 ? (
          <p className="text-sm text-muted-foreground">
            No backups were requested. You can request one when changing mods,
            worlds or the configuration.
          </p>
        ) : (
          <ul className="divide-y divide-border/60">
            {data.backups.map((backup) => (
              <li
                key={backup.id}
                className="flex flex-wrap items-center gap-3 py-2"
              >
                <span className="rounded border border-status-starting/40 bg-status-starting/10 px-1.5 py-0.5 text-[11px] font-medium text-status-starting">
                  {backup.isMock ? 'Mock – no data stored' : 'Backup'}
                </span>
                <span className="min-w-0 flex-1 text-sm text-foreground">
                  {backup.reason}
                </span>
                <span className="text-xs text-muted-foreground">
                  {formatDateTime(backup.createdAt)}
                </span>
                <span
                  className="text-xs text-muted-foreground"
                  title="Restoring is not available for mock backups."
                >
                  Restore unavailable
                </span>
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  )
}
