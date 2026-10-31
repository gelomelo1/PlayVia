import { useGetApiMyServersServerIdStatistics } from '../../api/generated/server-management/server-management'
import type {
  MetricState,
  ServerStatisticDto,
} from '../../api/generated/models'
import { formatDateTime } from '../../utils/format'
import { FeatureBadge } from './FeatureNotice'

const STATE_LABELS: Record<MetricState, string> = {
  available: '',
  notRunning: 'Server not running',
  unsupported: 'Not supported',
  unavailable: 'Unavailable',
}

function formatNumber(value: number) {
  return Number.isInteger(value)
    ? value.toLocaleString()
    : value.toLocaleString(undefined, { maximumFractionDigits: 2 })
}

/** One query-type feature; values appear only when the server reported them. */
export function StatisticTile({
  statistic,
}: {
  statistic: ServerStatisticDto
}) {
  const { feature } = statistic
  const available = statistic.state === 'available'
  const isList = feature.key === 'player-list' || statistic.items.length > 0
  return (
    <div
      className="rounded-lg border border-border bg-secondary/30 p-4"
      data-testid={`statistic-${feature.key}`}
      title={feature.requirements || undefined}
    >
      <div className="flex items-start justify-between gap-2">
        <p className="text-xs uppercase tracking-wider text-muted-foreground">
          {feature.name}
        </p>
        {feature.availability !== 'available' && (
          <FeatureBadge feature={feature} />
        )}
      </div>
      {available && isList ? (
        statistic.items.length > 0 ? (
          <ul className="mt-2 flex flex-wrap gap-2">
            {statistic.items.map((name) => (
              <li
                key={name}
                className="rounded bg-secondary px-2 py-0.5 font-mono text-xs text-foreground"
              >
                {name}
              </li>
            ))}
          </ul>
        ) : (
          <p className="mt-1 text-sm text-secondary-foreground">
            {statistic.message ?? 'Nobody is online.'}
          </p>
        )
      ) : available && statistic.value !== null ? (
        <p className="mt-1 font-display text-2xl font-bold text-foreground">
          {formatNumber(statistic.value)}
          {statistic.maximum !== null && (
            <span className="text-base font-semibold text-muted-foreground">
              {' '}
              / {formatNumber(statistic.maximum)}
            </span>
          )}
          <span className="ml-1 text-sm font-normal text-muted-foreground">
            {feature.unit}
          </span>
        </p>
      ) : (
        <p className="mt-1 text-sm font-medium text-secondary-foreground">
          {STATE_LABELS[statistic.state] || 'Unavailable'}
        </p>
      )}
      {statistic.message && !(available && isList) && (
        <p className="mt-1 text-xs text-muted-foreground">
          {statistic.message}
        </p>
      )}
      {available && statistic.observedAt && (
        <p className="mt-1 text-[11px] text-muted-foreground">
          Observed {formatDateTime(statistic.observedAt)}
        </p>
      )}
      {!available && feature.requirements && (
        <p className="mt-1 text-[11px] text-muted-foreground">
          {feature.requirements}
        </p>
      )}
    </div>
  )
}

/**
 * Every read/query feature the adapter registry knows for this server, in
 * registry order, with values read live by the backend.
 */
export function LiveGameStatisticsCard({ serverId }: { serverId: string }) {
  const statistics = useGetApiMyServersServerIdStatistics(serverId, {
    query: { retry: false, staleTime: 0 },
  })
  const data = statistics.data

  return (
    <section
      className="w-full rounded-lg border border-border bg-card p-4"
      aria-labelledby="live-game-statistics"
      data-testid="live-game-statistics"
    >
      <h3
        id="live-game-statistics"
        className="mb-3 text-xs font-semibold uppercase tracking-wider text-muted-foreground"
      >
        Live Game Statistics
      </h3>
      {statistics.isPending ? (
        <div
          className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4"
          role="status"
          aria-label="Loading statistics"
        >
          {Array.from({ length: 4 }, (_, index) => (
            <div
              key={index}
              className="h-24 animate-pulse rounded-lg border border-border bg-secondary/30"
            />
          ))}
        </div>
      ) : !data ? (
        <p className="text-sm text-status-error">
          The live statistics could not be loaded. They are retried with the
          next refresh.
        </p>
      ) : data.statistics.length === 0 ? (
        <p className="text-sm text-muted-foreground">
          No live game statistics are currently supported for this server: its
          adapter registers no read-only statistics.
        </p>
      ) : (
        <>
          {statistics.isError && (
            <p className="mb-2 text-xs text-status-error">
              Refreshing failed; values from {formatDateTime(data.generatedAt)}{' '}
              are shown.
            </p>
          )}
          {data.statistics.every((item) => item.state === 'unsupported') && (
            <p className="mb-3 text-sm text-muted-foreground">
              No live game statistics are currently supported for this server.
            </p>
          )}
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
            {data.statistics.map((statistic) => (
              <StatisticTile
                key={statistic.feature.key}
                statistic={statistic}
              />
            ))}
          </div>
        </>
      )}
    </section>
  )
}
