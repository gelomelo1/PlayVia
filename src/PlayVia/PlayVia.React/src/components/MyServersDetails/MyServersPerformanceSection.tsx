import { useState } from 'react'
import { useGetApiMyServersServerIdMetricsHistory } from '../../api/generated/server-management/server-management'
import type { ServerDetailsDto } from '../../api/generated/models'
import { formatDateTime } from '../../utils/format'
import { InlineAlert } from '../Common/InlineAlert'
import { FeatureNotice } from './FeatureNotice'
import { findFeature } from './features'
import { PlayerHistoryChart } from './PlayerHistoryChart'

const RANGES = [
  { hours: 6, label: '6 hours' },
  { hours: 24, label: '24 hours' },
  { hours: 72, label: '3 days' },
  { hours: 168, label: '7 days' },
] as const

export function MyServersPerformanceSection({
  details,
}: {
  details: ServerDetailsDto
}) {
  const [hours, setHours] = useState<number>(24)
  const history = useGetApiMyServersServerIdMetricsHistory(
    details.server.id,
    { metric: 'player-count', hours },
    { query: { retry: false, staleTime: 0 } },
  )
  const feature = findFeature(details.features, 'player-history')
  const data = history.data
  const canChart =
    data &&
    (data.availability === 'available' || data.availability === 'unavailable')

  return (
    <div className="space-y-4">
      <FeatureNotice feature={feature} />
      <div className="rounded-lg border border-border bg-card p-4">
        <div className="mb-3 flex flex-wrap items-start justify-between gap-3">
          <div>
            <h2 className="font-display text-base font-semibold text-foreground">
              Players online
            </h2>
            <p className="text-xs text-muted-foreground">
              {data
                ? `${formatDateTime(data.from)} – ${formatDateTime(data.to)} · recorded about every ${Math.round(data.sampleIntervalSeconds / 60)} minutes · unit: ${data.unit}`
                : `Last ${hours} hours`}
            </p>
          </div>
          <div className="flex gap-1" role="group" aria-label="Time range">
            {RANGES.map((range) => (
              <button
                key={range.hours}
                type="button"
                aria-pressed={hours === range.hours}
                onClick={() => setHours(range.hours)}
                className={`rounded-md border px-2.5 py-1 text-xs font-medium ${
                  hours === range.hours
                    ? 'border-primary bg-primary/15 text-foreground'
                    : 'border-border bg-secondary text-secondary-foreground hover:text-foreground'
                }`}
              >
                {range.label}
              </button>
            ))}
          </div>
        </div>

        {history.isPending ? (
          <div
            className="h-[220px] animate-pulse rounded bg-secondary"
            role="status"
            aria-label="Loading history"
          />
        ) : !data ? (
          <InlineAlert tone="error">
            The player history could not be loaded. Try again with the refresh
            button.
          </InlineAlert>
        ) : !canChart ? (
          <p className="py-10 text-center text-sm text-muted-foreground">
            {data.message ?? 'Player history is not available for this server.'}
          </p>
        ) : data.points.length === 0 ? (
          <p className="py-10 text-center text-sm text-muted-foreground">
            {data.message ?? 'No observations were recorded in this range.'}
          </p>
        ) : (
          <>
            <PlayerHistoryChart
              points={data.points}
              from={data.from}
              to={data.to}
              sampleIntervalSeconds={data.sampleIntervalSeconds}
              unit={data.unit}
              label={data.label}
            />
            <p className="mt-2 text-xs text-muted-foreground">
              Gaps mean no observation was recorded (for example while the
              server was stopped).
            </p>
            <details className="mt-3">
              <summary className="cursor-pointer text-xs font-medium text-secondary-foreground hover:text-foreground">
                Show data table ({data.points.length} observations)
              </summary>
              <div className="mt-2 max-h-64 overflow-auto">
                <table className="w-full text-left text-xs">
                  <thead className="text-muted-foreground">
                    <tr>
                      <th className="py-1 pr-4 font-medium">Observed at</th>
                      <th className="py-1 font-medium">Players</th>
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
                        <td className="py-1">{point.value}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </details>
          </>
        )}
      </div>
      <p className="text-xs text-muted-foreground">
        Only the player count is recorded over time. TPS, MSPT and entity counts
        are shown live on the General tab.
      </p>
    </div>
  )
}
