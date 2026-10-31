import type { ServerDetailsDto } from '../../api/generated/models'
import HostingModeBadge from '../Common/HostingModeBadge'
import { RefreshButton } from '../Common/RefreshButton'
import StatusBadge from '../Common/StatusBadge'
import { RefreshIntervalSelect } from '../MyServers/RefreshIntervalSelect'
import { ServerOperationProgress } from '../MyServers/ServerOperationProgress'
import { usePreferencesStore } from '../../contexts/preferences-store'
import { LastUpdated } from './LastUpdated'

interface MyServersHeaderSectionProps {
  details: ServerDetailsDto
  busy: boolean
  isRefreshing: boolean
  secondsUntilRefresh: number | null
  lastUpdatedAt: number
  onRefresh: () => void
  onBack: () => void
  onStart: () => void
  onStop: () => void
  onRestart: () => void
  onStartMaintenance: () => void
  onStopMaintenance: () => void
  onCancelOperation: (operationId: string) => void
}

export function MyServersHeaderSection({
  details,
  busy,
  isRefreshing,
  secondsUntilRefresh,
  lastUpdatedAt,
  onRefresh,
  onBack,
  onStart,
  onStop,
  onRestart,
  onStartMaintenance,
  onStopMaintenance,
  onCancelOperation,
}: MyServersHeaderSectionProps) {
  const { server, definition, actions } = details
  const operation =
    server.currentOperation ??
    server.lastFailedOperation ??
    server.lastNotedOperation ??
    null
  const working = server.currentOperation !== null || busy
  const interval = usePreferencesStore(
    (state) => state.serverRefreshIntervalSeconds,
  )
  const setInterval = usePreferencesStore(
    (state) => state.setServerRefreshIntervalSeconds,
  )

  return (
    <>
      <button
        type="button"
        onClick={onBack}
        className="mb-5 flex w-fit items-center gap-1.5 text-sm text-muted-foreground transition-colors hover:text-foreground"
      >
        <svg
          className="h-4 w-4"
          fill="none"
          viewBox="0 0 24 24"
          stroke="currentColor"
          strokeWidth={2}
          aria-hidden="true"
        >
          <path
            strokeLinecap="round"
            strokeLinejoin="round"
            d="M15 19l-7-7 7-7"
          />
        </svg>
        My Servers
      </button>

      <div className="relative mb-5 overflow-hidden rounded-xl border border-border bg-secondary">
        {server.game.coverImage && (
          <img
            src={server.game.coverImage}
            alt=""
            className="absolute inset-0 h-full w-full object-cover opacity-20"
          />
        )}
        <div className="absolute inset-0 bg-gradient-to-r from-background via-background/80 to-transparent" />
        <div className="relative flex flex-col gap-4 p-4 sm:p-6 lg:flex-row lg:items-end">
          <div className="min-w-0 flex-1">
            <h1 className="truncate font-display text-xl font-bold text-foreground sm:text-3xl">
              {server.name}
            </h1>
            <p className="mt-0.5 text-sm text-muted-foreground">
              {server.game.name || 'Game metadata unavailable'} ·{' '}
              {definition.name} · v{definition.version}
            </p>
            <div className="mt-2 flex flex-wrap items-center gap-2">
              <StatusBadge status={server.status} />
              {server.maintenanceSince && (
                <span
                  className="rounded border border-status-starting/40 bg-status-starting/10 px-1.5 py-0.5 text-xs font-medium text-status-starting"
                  title="The container runs with the server's files but without the game."
                >
                  Maintenance mode
                </span>
              )}
              <HostingModeBadge hostingMode={server.hostingMode} />
              <span
                className={`rounded border px-1.5 py-0.5 text-xs font-medium ${
                  definition.isOfficial
                    ? 'border-primary/40 bg-primary/10 text-primary'
                    : 'border-status-starting/40 bg-status-starting/10 text-status-starting'
                }`}
              >
                {definition.isOfficial
                  ? 'Official definition'
                  : 'Community definition'}
              </span>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            {actions.canStartMaintenance && (
              <button
                type="button"
                disabled={working}
                onClick={onStartMaintenance}
                title="Start the container without the game, to repair the server in the terminal or the file manager."
                className="rounded-md border border-border bg-secondary/70 px-2.5 py-1 text-xs font-medium text-secondary-foreground hover:text-foreground disabled:cursor-not-allowed disabled:opacity-50"
              >
                Maintenance…
              </button>
            )}
            {actions.canStopMaintenance && (
              <button
                type="button"
                disabled={working}
                onClick={onStopMaintenance}
                className="rounded-md border border-status-starting/40 bg-status-starting/10 px-2.5 py-1 text-xs font-medium text-status-starting hover:bg-status-starting/20 disabled:cursor-not-allowed disabled:opacity-50"
              >
                End maintenance
              </button>
            )}
            {actions.canStart && (
              <button
                type="button"
                disabled={working}
                onClick={onStart}
                className="rounded-md border border-status-running/40 bg-status-running/15 px-4 py-2 text-sm font-semibold text-status-running hover:bg-status-running/25 disabled:cursor-not-allowed disabled:opacity-50"
              >
                Start
              </button>
            )}
            {actions.canRestart && (
              <button
                type="button"
                disabled={working}
                onClick={onRestart}
                className="rounded-md border border-border bg-secondary px-4 py-2 text-sm font-semibold text-secondary-foreground hover:text-foreground disabled:cursor-not-allowed disabled:opacity-50"
              >
                Restart…
              </button>
            )}
            {actions.canStop && (
              <button
                type="button"
                disabled={working}
                onClick={onStop}
                className="rounded-md border border-red-500/30 bg-red-500/10 px-4 py-2 text-sm font-semibold text-red-400 hover:bg-red-500/20 disabled:cursor-not-allowed disabled:opacity-50"
              >
                Stop…
              </button>
            )}
          </div>
        </div>
      </div>

      <div className="mb-4 flex flex-wrap items-center justify-end gap-2">
        <LastUpdated at={lastUpdatedAt} />
        <RefreshIntervalSelect value={interval} onChange={setInterval} />
        <RefreshButton
          isRefreshing={isRefreshing}
          secondsUntilRefresh={secondsUntilRefresh}
          onRefresh={onRefresh}
        />
      </div>

      {operation && (
        <div className="mb-4 space-y-2">
          <ServerOperationProgress operation={operation} expanded />
          {actions.canCancelCurrentOperation && server.currentOperation && (
            <button
              type="button"
              disabled={busy}
              onClick={() =>
                onCancelOperation(server.currentOperation!.operationId)
              }
              className="rounded-md border border-border bg-secondary px-3 py-1.5 text-xs font-semibold text-secondary-foreground hover:text-foreground disabled:opacity-50"
            >
              {server.currentOperation.stage === 'warningPlayers'
                ? 'Cancel the countdown'
                : 'Cancel this operation'}
            </button>
          )}
        </div>
      )}
    </>
  )
}
