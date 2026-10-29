import {
  useGetApiMyServersServerIdMetricsHistory,
  useGetApiMyServersServerIdResources,
} from '../../api/generated/server-management/server-management'
import type {
  ServerDetailsDto,
  ServerResourceUsageDto,
} from '../../api/generated/models'
import { formatBytes, formatDateTime } from '../../utils/format'
import { InfoCard } from '../Common/InfoCard'
import { MetricHistoryChart } from './MetricHistoryChart'

/** The previous 24 hours, as recorded by the backend's sampling job. */
const HISTORY_HOURS = 24

const HISTORIES = [
  {
    metric: 'player-count',
    title: 'Player count',
    format: (value: number) => `${Math.round(value)}`,
  },
  {
    metric: 'cpu-percent',
    title: 'CPU usage',
    format: (value: number) => `${value.toFixed(value < 10 ? 1 : 0)} %`,
  },
  {
    metric: 'memory-bytes',
    title: 'RAM usage',
    format: (value: number) => formatBytes(value),
  },
] as const

function CurrentValue({
  label,
  value,
  detail,
}: {
  label: string
  value: string | null
  detail: string
}) {
  return (
    <div
      className="rounded-lg border border-border bg-secondary/30 p-4"
      data-testid={`current-${label.toLowerCase()}`}
    >
      <p className="text-xs uppercase tracking-wider text-muted-foreground">
        {label}
      </p>
      <p className="mt-1 font-display text-2xl font-bold text-foreground">
        {value ?? (
          <span className="text-sm font-medium text-secondary-foreground">
            Not available
          </span>
        )}
      </p>
      <p className="mt-1 text-xs text-muted-foreground">{detail}</p>
    </div>
  )
}

function CurrentUsage({ usage }: { usage: ServerResourceUsageDto }) {
  const available = usage.state === 'available'
  const memory =
    available && usage.memoryUsageBytes !== null
      ? formatBytes(usage.memoryUsageBytes)
      : null
  return (
    <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
      <CurrentValue
        label="CPU"
        value={
          available && usage.cpuPercent !== null
            ? `${usage.cpuPercent.toFixed(1)} %`
            : null
        }
        detail={
          available
            ? 'Percent of one CPU core; several cores can exceed 100 %.'
            : (usage.message ?? 'The runtime reports no CPU usage.')
        }
      />
      <CurrentValue
        label="RAM"
        value={memory}
        detail={
          memory === null
            ? (usage.message ?? 'The runtime reports no memory usage.')
            : usage.memoryLimitBytes !== null && usage.memoryPercent !== null
              ? `${usage.memoryPercent.toFixed(1)} % of the ${formatBytes(usage.memoryLimitBytes)} limit`
              : 'No memory limit is reported.'
        }
      />
    </div>
  )
}

function HistoryPanel({
  serverId,
  metric,
  title,
  format,
}: {
  serverId: string
  metric: string
  title: string
  format: (value: number) => string
}) {
  const history = useGetApiMyServersServerIdMetricsHistory(
    serverId,
    { metric, hours: HISTORY_HOURS },
    { query: { retry: false, staleTime: 0 } },
  )
  const data = history.data
  const canChart =
    data &&
    (data.availability === 'available' || data.availability === 'unavailable')

  return (
    <div
      className="rounded-lg border border-border bg-card p-4"
      data-testid={`history-${metric}`}
    >
      <h3 className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
        {title} · last {HISTORY_HOURS} hours
      </h3>
      <p className="mb-3 text-xs text-muted-foreground">
        {data
          ? `${formatDateTime(data.from)} – ${formatDateTime(data.to)} · recorded about every ${Math.round(data.sampleIntervalSeconds / 60)} minutes · unit: ${data.unit}`
          : `Last ${HISTORY_HOURS} hours`}
      </p>
      {history.isPending ? (
        <div
          className="h-[220px] animate-pulse rounded bg-secondary"
          role="status"
          aria-label={`Loading ${title.toLowerCase()} history`}
        />
      ) : !data ? (
        <p className="py-10 text-center text-sm text-status-error">
          The {title.toLowerCase()} history could not be loaded. Try the refresh
          button.
        </p>
      ) : !canChart ? (
        <p className="py-10 text-center text-sm text-muted-foreground">
          {data.message ?? `${title} history is not available for this server.`}
        </p>
      ) : data.points.length === 0 ? (
        <p className="py-10 text-center text-sm text-muted-foreground">
          {data.message ?? 'No observations were recorded in this range.'}
        </p>
      ) : (
        <>
          <MetricHistoryChart
            points={data.points}
            from={data.from}
            to={data.to}
            sampleIntervalSeconds={data.sampleIntervalSeconds}
            unit={data.unit}
            label={data.label}
            formatValue={format}
          />
          <details className="mt-3">
            <summary className="cursor-pointer text-xs font-medium text-secondary-foreground hover:text-foreground">
              Show data table ({data.points.length} observations)
            </summary>
            <div className="mt-2 max-h-64 overflow-auto">
              <table className="w-full text-left text-xs">
                <thead className="text-muted-foreground">
                  <tr>
                    <th className="py-1 pr-4 font-medium">Observed at</th>
                    <th className="py-1 font-medium">{data.label}</th>
                  </tr>
                </thead>
                <tbody className="font-mono text-foreground">
                  {data.points.map((point) => (
                    <tr
                      key={point.observedAt}
                      className="border-t border-border/50"
                    >
                      <td className="py-1 pr-4">
                        {formatDateTime(point.observedAt)}
                      </td>
                      <td className="py-1">{format(point.value)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </details>
        </>
      )}
    </div>
  )
}

/** Current CPU and RAM from the runtime, and recorded 24-hour history. */
export function MyServersPerformanceSection({
  details,
}: {
  details: ServerDetailsDto
}) {
  const serverId = details.server.id
  const usage = useGetApiMyServersServerIdResources(serverId, {
    query: { retry: false, staleTime: 0 },
  })

  return (
    <div className="space-y-4">
      <InfoCard title="Current resource usage">
        {usage.isPending ? (
          <div
            className="h-24 animate-pulse rounded bg-secondary"
            role="status"
            aria-label="Loading resource usage"
          />
        ) : !usage.data ? (
          <p className="text-sm text-status-error">
            The resource usage could not be loaded.
          </p>
        ) : (
          <>
            <CurrentUsage usage={usage.data} />
            {usage.data.observedAt && (
              <p className="mt-2 text-[11px] text-muted-foreground">
                Measured {formatDateTime(usage.data.observedAt)}
              </p>
            )}
          </>
        )}
      </InfoCard>
      {HISTORIES.map((history) => (
        <HistoryPanel key={history.metric} serverId={serverId} {...history} />
      ))}
      <p className="text-xs text-muted-foreground">
        Gaps mean no observation was recorded (for example while the server was
        stopped or unreachable). Nothing is interpolated.
      </p>
    </div>
  )
}
