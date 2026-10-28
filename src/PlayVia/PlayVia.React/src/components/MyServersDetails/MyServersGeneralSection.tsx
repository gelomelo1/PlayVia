import { useGetApiMyServersServerIdMetrics } from '../../api/generated/server-management/server-management'
import type {
  MetricState,
  ServerDetailsDto,
  ServerMetricDto,
} from '../../api/generated/models'
import { HOSTING_MODE_LABELS } from '../../constants/hosting-modes'
import { formatDateTime, formatDuration } from '../../utils/format'
import { InfoCard } from '../Common/InfoCard'
import { InfoRow } from '../Common/InfoRow'
import { InlineAlert } from '../Common/InlineAlert'
import StatusBadge from '../Common/StatusBadge'
import { ServerMonitoringDetails } from '../MyServers/ServerMonitoringDetails'
import { FeatureBadge } from './FeatureNotice'

const STATE_LABELS: Record<MetricState, string> = {
  available: '',
  notRunning: 'Server not running',
  unsupported: 'Not supported',
  unavailable: 'Unavailable',
}

function formatValue(metric: ServerMetricDto) {
  if (metric.value === null) return null
  return Number.isInteger(metric.value)
    ? metric.value.toLocaleString()
    : metric.value.toLocaleString(undefined, { maximumFractionDigits: 2 })
}

/** One live metric; values are shown only when the server reported them. */
export function MetricTile({ metric }: { metric: ServerMetricDto }) {
  const value = metric.state === 'available' ? formatValue(metric) : null
  return (
    <div
      className="rounded-lg border border-border bg-card p-4"
      data-testid={`metric-${metric.key}`}
    >
      <p className="text-xs uppercase tracking-wider text-muted-foreground">
        {metric.label}
      </p>
      {value !== null ? (
        <p className="mt-1 font-display text-2xl font-bold text-foreground">
          {value}
          <span className="ml-1 text-sm font-normal text-muted-foreground">
            {metric.unit}
          </span>
        </p>
      ) : (
        <p className="mt-1 text-sm font-medium text-secondary-foreground">
          {STATE_LABELS[metric.state] || 'Unavailable'}
        </p>
      )}
      {metric.message && (
        <p className="mt-1 text-xs text-muted-foreground">{metric.message}</p>
      )}
    </div>
  )
}

export function MyServersGeneralSection({
  details,
}: {
  details: ServerDetailsDto
}) {
  const { server, definition, adapter } = details
  const metrics = useGetApiMyServersServerIdMetrics(server.id, {
    query: { retry: false, staleTime: 0 },
  })

  return (
    <div className="space-y-5">
      {!definition.isOfficial && (
        <InlineAlert tone="info" title="Community definition">
          This server uses a definition that is not published by PlayVia. Its
          compatibility and runtime behavior may not be fully verified.
          Configuration, mod, world and metric support depends on what the
          definition actually implements and on the validation results below.
        </InlineAlert>
      )}

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
        <InfoCard title="Server">
          <InfoRow
            label="Status"
            value={<StatusBadge status={server.status} size="sm" />}
          />
          <InfoRow
            label="Uptime"
            value={
              server.uptimeSeconds === null
                ? '—'
                : formatDuration(server.uptimeSeconds)
            }
            mono
          />
          <InfoRow
            label="Hosting"
            value={HOSTING_MODE_LABELS[server.hostingMode]}
          />
          <InfoRow label="Created" value={formatDateTime(server.createdAt)} />
        </InfoCard>
        <InfoCard title="Game and version">
          <InfoRow
            label="Game"
            value={server.game.name || 'Metadata unavailable'}
          />
          <InfoRow label="Definition" value={definition.name} />
          <InfoRow label="Version" value={definition.version} mono />
          <InfoRow
            label="Configuration revision"
            value={String(details.configurationRevision)}
            mono
          />
        </InfoCard>
        <InfoCard title="Adapter">
          <InfoRow label="Adapter" value={adapter?.name ?? 'None declared'} />
          <InfoRow
            label="Features verified"
            value={
              adapter?.featuresVerifiedAt
                ? formatDateTime(adapter.featuresVerifiedAt)
                : 'Not verified'
            }
          />
          <InfoRow
            label="Publisher"
            value={definition.isOfficial ? 'PlayVia (official)' : 'Community'}
          />
        </InfoCard>
      </div>

      <div>
        <h2 className="mb-3 font-display text-base font-semibold text-foreground">
          Live metrics
        </h2>
        {metrics.isPending ? (
          <div
            className="grid grid-cols-2 gap-3 md:grid-cols-5"
            role="status"
            aria-label="Loading metrics"
          >
            {Array.from({ length: 5 }, (_, index) => (
              <div
                key={index}
                className="h-24 animate-pulse rounded-lg border border-border bg-card"
              />
            ))}
          </div>
        ) : !metrics.data ? (
          <InlineAlert tone="error">
            The metrics could not be loaded. They are retried with the next
            refresh.
          </InlineAlert>
        ) : (
          <>
            {metrics.isError && (
              <p className="mb-2 text-xs text-status-error">
                Refreshing metrics failed; values from{' '}
                {formatDateTime(metrics.data.generatedAt)} are shown.
              </p>
            )}
            <div className="grid grid-cols-2 gap-3 md:grid-cols-5">
              {metrics.data.metrics.map((metric) => (
                <MetricTile key={metric.key} metric={metric} />
              ))}
            </div>
            <div className="mt-3 rounded-lg border border-border bg-card p-4">
              <p className="text-xs uppercase tracking-wider text-muted-foreground">
                Players online
              </p>
              {metrics.data.players.namesSupported ? (
                metrics.data.players.names.length > 0 ? (
                  <ul className="mt-2 flex flex-wrap gap-2">
                    {metrics.data.players.names.map((name) => (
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
                    {metrics.data.players.message ?? 'Nobody is online.'}
                  </p>
                )
              ) : (
                <p className="mt-1 text-sm text-secondary-foreground">
                  {metrics.data.players.message ??
                    'Player names are not available for this server.'}
                </p>
              )}
            </div>
          </>
        )}
      </div>

      <div>
        <h2 className="mb-3 font-display text-base font-semibold text-foreground">
          Container
        </h2>
        <ServerMonitoringDetails monitoring={server.monitoring} />
      </div>

      <div>
        <h2 className="mb-3 font-display text-base font-semibold text-foreground">
          Features
        </h2>
        <ul className="divide-y divide-border/60 rounded-lg border border-border bg-card">
          {details.features.map((feature) => (
            <li
              key={feature.key}
              className="flex flex-col gap-1 px-4 py-2.5 sm:flex-row sm:items-start sm:gap-3"
            >
              <span className="w-48 flex-shrink-0 text-sm font-medium text-foreground">
                {feature.name}
              </span>
              <FeatureBadge feature={feature} />
              <span className="min-w-0 flex-1 text-xs text-muted-foreground">
                {feature.reason ?? feature.description}
              </span>
            </li>
          ))}
        </ul>
      </div>
    </div>
  )
}
