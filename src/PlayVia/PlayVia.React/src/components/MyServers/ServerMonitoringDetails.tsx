import type { ServerMonitoringDto } from '../../api/generated/models'
import { formatBytes } from '../../utils/format'

function Detail({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <p className="text-[11px] uppercase tracking-wider text-muted-foreground">
        {label}
      </p>
      <p className="mt-0.5 truncate font-mono text-xs text-foreground">
        {value}
      </p>
    </div>
  )
}

/** Container and game monitoring snapshot; unavailable data is labelled. */
export function ServerMonitoringDetails({
  monitoring,
}: {
  monitoring: ServerMonitoringDto
}) {
  const { container, game } = monitoring
  return (
    <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
      <div className="rounded-md border border-border bg-secondary/40 p-3">
        <p className="mb-2 text-xs font-semibold text-foreground">Container</p>
        {container.availability === 'available' ? (
          <div className="grid grid-cols-2 gap-2">
            <Detail
              label="State"
              value={container.isRunning ? 'Running' : 'Not running'}
            />
            <Detail label="Health" value={container.health ?? 'Unknown'} />
            <Detail
              label="CPU"
              value={
                container.cpuPercent === null
                  ? 'Unavailable'
                  : `${container.cpuPercent.toFixed(1)}%`
              }
            />
            <Detail
              label="Memory"
              value={
                container.memoryUsageBytes === null
                  ? 'Unavailable'
                  : `${formatBytes(container.memoryUsageBytes)}${
                      container.memoryLimitBytes
                        ? ` / ${formatBytes(container.memoryLimitBytes)}`
                        : ''
                    }`
              }
            />
          </div>
        ) : (
          <p className="text-xs text-muted-foreground">
            {container.message ?? 'Container information is unavailable.'}
          </p>
        )}
      </div>
      <div className="rounded-md border border-border bg-secondary/40 p-3">
        <p className="mb-2 text-xs font-semibold text-foreground">Game</p>
        {game.availability === 'available' ? (
          <div className="grid grid-cols-2 gap-2">
            <Detail
              label="Players"
              value={
                game.onlinePlayers === null
                  ? 'Unavailable'
                  : `${game.onlinePlayers}/${game.maxPlayers ?? '?'}`
              }
            />
            <Detail label="Version" value={game.version ?? 'Unavailable'} />
            <Detail
              label="Response"
              value={
                game.responseTimeMs === null
                  ? 'Unavailable'
                  : `${game.responseTimeMs} ms`
              }
            />
            <Detail label="MOTD" value={game.motd ?? '—'} />
          </div>
        ) : (
          <p className="text-xs text-muted-foreground">
            {game.message ?? 'Game information is unavailable.'}
          </p>
        )}
      </div>
    </div>
  )
}
