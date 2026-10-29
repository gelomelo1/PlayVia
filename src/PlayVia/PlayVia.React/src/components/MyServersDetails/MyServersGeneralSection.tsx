import { Link } from 'react-router'
import type { ServerDetailsDto } from '../../api/generated/models'
import { formatDateTime, formatDuration } from '../../utils/format'
import { InfoCard } from '../Common/InfoCard'
import { InfoRow } from '../Common/InfoRow'
import { InlineAlert } from '../Common/InlineAlert'
import StatusBadge from '../Common/StatusBadge'
import { LiveGameStatisticsCard } from './LiveGameStatisticsCard'

/** A value the backend could not provide, stated instead of left blank. */
function Unavailable({ children }: { children: React.ReactNode }) {
  return <span className="font-normal text-muted-foreground">{children}</span>
}

function gameVersion({ gameVersion }: ServerDetailsDto) {
  if (gameVersion.reported) return gameVersion.reported
  if (gameVersion.declared) {
    return (
      <Unavailable>{gameVersion.declared} (declared, not reported)</Unavailable>
    )
  }
  return <Unavailable>Not reported</Unavailable>
}

function players({ server }: ServerDetailsDto) {
  const game = server.monitoring.game
  if (game.availability === 'available' && game.onlinePlayers !== null) {
    return game.maxPlayers === null
      ? `${game.onlinePlayers} / unknown`
      : `${game.onlinePlayers} / ${game.maxPlayers}`
  }
  return (
    <Unavailable>
      {game.availability === 'notRunning'
        ? 'Not available: the server is not running'
        : game.availability === 'notConfigured'
          ? 'Not available: no player count source'
          : 'Not available right now'}
    </Unavailable>
  )
}

/**
 * Server, connection and runtime information followed by live statistics.
 * Every row is always present; missing values say why they are missing.
 */
export function MyServersGeneralSection({
  details,
}: {
  details: ServerDetailsDto
}) {
  const { server, definition, connection, hosting } = details
  const definitionPath = `/games/${server.game.id}/server-definitions/${definition.id}`
  const billing = hosting.billing

  return (
    <div className="space-y-5">
      {!definition.isOfficial && (
        <InlineAlert tone="info" title="Community definition">
          This server uses a definition that is not published by PlayVia. Its
          compatibility and runtime behavior may not be fully verified. Feature
          support depends on what the definition version declares and on the
          validation results shown on the Management tab.
        </InlineAlert>
      )}

      <div
        className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3"
        data-testid="server-info-cards"
      >
        <InfoCard title="Server Info">
          <InfoRow label="Name" value={server.name} />
          <InfoRow
            label="Game"
            value={
              server.game.name || (
                <Unavailable>Metadata unavailable</Unavailable>
              )
            }
          />
          <InfoRow label="Version" value={gameVersion(details)} mono />
          <InfoRow
            label="Status"
            value={<StatusBadge status={server.status} size="sm" />}
          />
          <InfoRow label="Created" value={formatDateTime(server.createdAt)} />
          <InfoRow
            label="Server Definition"
            value={
              <Link
                to={definitionPath}
                className="text-primary underline-offset-2 hover:underline"
              >
                {definition.name}
              </Link>
            }
          />
          <InfoRow
            label="Server Definition Version"
            value={
              <Link
                to={`${definitionPath}#version-${definition.versionId}`}
                title={`Version ID ${definition.versionId}`}
                className="text-primary underline-offset-2 hover:underline"
              >
                {definition.version}
              </Link>
            }
            mono
          />
        </InfoCard>

        <InfoCard title="Connection">
          <InfoRow
            label="IP Address"
            value={
              connection.ipAddress ?? <Unavailable>Not assigned</Unavailable>
            }
            mono
          />
          <InfoRow
            label="Port"
            value={
              connection.port !== null ? (
                String(connection.port)
              ) : (
                <Unavailable>Not assigned</Unavailable>
              )
            }
            mono
          />
          <InfoRow
            label="Address"
            value={
              connection.address ?? (
                <Unavailable>
                  {connection.unavailableReason ?? 'Not assigned'}
                </Unavailable>
              )
            }
            mono
          />
          <InfoRow label="Provider" value={hosting.provider} />
          <InfoRow label="Region" value={hosting.region} />
          {connection.note && (
            <p className="pt-2 text-xs text-muted-foreground">
              {connection.note}
            </p>
          )}
        </InfoCard>

        <InfoCard title="Runtime">
          <InfoRow label="Players" value={players(details)} mono />
          <InfoRow
            label="Uptime"
            value={
              server.uptimeSeconds === null ? (
                <Unavailable>Not running</Unavailable>
              ) : (
                formatDuration(server.uptimeSeconds)
              )
            }
            mono
          />
          <InfoRow label="Instance" value={hosting.instance} />
          <InfoRow
            label="Monthly Cost"
            value={
              billing.available && billing.monthlyCost !== null ? (
                `${billing.monthlyCost.toFixed(2)} ${billing.currency ?? ''}`.trim()
              ) : (
                <Unavailable>Not available</Unavailable>
              )
            }
          />
          {!billing.available && (
            <p className="pt-2 text-xs text-muted-foreground">
              {billing.message}
            </p>
          )}
        </InfoCard>
      </div>

      <LiveGameStatisticsCard serverId={server.id} />
    </div>
  )
}
