import { useState } from 'react'
import { Link } from 'react-router'
import type { ServerCardDto } from '../../api/generated/models'
import HostingModeBadge from '../Common/HostingModeBadge'
import StatusBadge from '../Common/StatusBadge'
import { formatDuration } from '../../utils/format'
import { ServerMonitoringDetails } from './ServerMonitoringDetails'
import { ServerOperationProgress } from './ServerOperationProgress'

export type ServerAction = 'start' | 'stop' | 'restart' | 'delete'

interface ServerCardProps {
  server: ServerCardDto
  /** The action this page is currently submitting for the server, if any. */
  pendingAction?: ServerAction
  onAction: (server: ServerCardDto, action: ServerAction) => void
}

export function ServerCard({
  server,
  pendingAction,
  onAction,
}: ServerCardProps) {
  const [expanded, setExpanded] = useState(false)
  const [confirmingDelete, setConfirmingDelete] = useState(false)
  const operation = server.currentOperation ?? server.lastFailedOperation
  const busy = server.currentOperation !== null || pendingAction !== undefined
  const game = server.monitoring.game
  const containerStopped =
    server.status === 'running' &&
    server.monitoring.container.availability === 'available' &&
    server.monitoring.container.isRunning === false
  const detailsId = `server-details-${server.id}`

  return (
    <div
      className={`group bg-card border rounded-lg overflow-hidden transition-all hover:shadow-lg hover:shadow-primary/10 ${
        server.status === 'failed'
          ? 'border-status-error/40'
          : 'border-border hover:border-primary/40'
      }`}
    >
      <div
        className="flex flex-col sm:flex-row cursor-pointer"
        onClick={() => setExpanded((value) => !value)}
        role="button"
        tabIndex={0}
        aria-expanded={expanded}
        aria-controls={detailsId}
        onKeyDown={(event) => {
          if (event.target !== event.currentTarget) return
          if (event.key === 'Enter' || event.key === ' ') {
            event.preventDefault()
            setExpanded((value) => !value)
          }
        }}
      >
        {/* Game art strip */}
        <div className="relative w-full sm:w-28 h-24 sm:h-auto flex-shrink-0 overflow-hidden bg-secondary">
          {server.game.coverImage ? (
            <img
              src={server.game.coverImage}
              alt={server.game.name}
              className="w-full h-full object-cover group-hover:scale-105 transition-transform duration-500"
              loading="lazy"
            />
          ) : (
            <div
              className="w-full h-full"
              role="img"
              aria-label="Cover art unavailable"
            />
          )}
          <div className="absolute inset-0 bg-gradient-to-r from-transparent to-card/60 hidden sm:block" />
          <div className="absolute inset-0 bg-gradient-to-b from-transparent to-card/70 sm:hidden" />
        </div>

        {/* Main info */}
        <div className="flex flex-1 flex-col sm:flex-row items-start sm:items-center px-4 py-3 gap-3 min-w-0">
          <div className="flex-1 min-w-0">
            <h3 className="font-display font-bold text-base text-foreground truncate">
              {server.name}
            </h3>
            <p className="text-xs text-muted-foreground mt-0.5 truncate">
              {server.game.name || 'Game metadata unavailable'} ·{' '}
              {server.definition.name} · v{server.definition.version}
            </p>

            <div className="flex flex-wrap items-center gap-2 mt-2">
              <StatusBadge status={server.status} size="sm" />
              <HostingModeBadge hostingMode={server.hostingMode} size="sm" />
              {containerStopped && (
                <span className="text-xs text-status-error">
                  Container not running
                </span>
              )}
            </div>
          </div>

          {/* Stats */}
          <div className="flex sm:flex-col items-start sm:items-end gap-3 sm:gap-1 flex-shrink-0 sm:text-right">
            {server.status === 'running' &&
              (game.availability === 'available' &&
              game.onlinePlayers !== null ? (
                <span className="text-xs text-muted-foreground font-mono">
                  {game.onlinePlayers}/{game.maxPlayers ?? '?'} players
                </span>
              ) : (
                <span
                  className="text-xs text-muted-foreground font-mono"
                  title={game.message ?? undefined}
                >
                  Players unavailable
                </span>
              ))}
            {server.uptimeSeconds !== null && (
              <span className="text-xs text-muted-foreground font-mono">
                Up {formatDuration(server.uptimeSeconds)}
              </span>
            )}
          </div>

          {/* Actions */}
          <div
            className="flex items-center gap-2 flex-shrink-0"
            onClick={(event) => event.stopPropagation()}
          >
            {confirmingDelete ? (
              <>
                <span className="text-xs text-muted-foreground">
                  Delete server and its data?
                </span>
                <button
                  type="button"
                  onClick={() => {
                    setConfirmingDelete(false)
                    onAction(server, 'delete')
                  }}
                  className="px-3 py-1.5 rounded-md bg-red-500/10 border border-red-500/30 text-red-400 text-xs font-semibold hover:bg-red-500/20 transition-colors"
                >
                  Delete
                </button>
                <button
                  type="button"
                  onClick={() => setConfirmingDelete(false)}
                  className="px-3 py-1.5 rounded-md border border-border bg-secondary text-xs font-medium text-secondary-foreground hover:text-foreground"
                >
                  Cancel
                </button>
              </>
            ) : (
              <>
                {server.actions.canStart && (
                  <button
                    type="button"
                    disabled={busy}
                    onClick={() => onAction(server, 'start')}
                    className="flex items-center gap-1.5 px-3 py-1.5 rounded-md bg-status-running/10 border border-status-running/30 text-status-running text-xs font-semibold hover:bg-status-running/20 transition-colors disabled:cursor-not-allowed disabled:opacity-50"
                  >
                    <svg
                      className="w-3 h-3"
                      fill="currentColor"
                      viewBox="0 0 24 24"
                    >
                      <path d="M8 5v14l11-7z" />
                    </svg>
                    {pendingAction === 'start' ? 'Starting…' : 'Start'}
                  </button>
                )}
                {server.actions.canRestart && (
                  <button
                    type="button"
                    disabled={busy}
                    onClick={() => onAction(server, 'restart')}
                    className="flex items-center gap-1.5 px-3 py-1.5 rounded-md border border-border bg-secondary text-secondary-foreground text-xs font-semibold hover:text-foreground transition-colors disabled:cursor-not-allowed disabled:opacity-50"
                  >
                    {pendingAction === 'restart' ? 'Restarting…' : 'Restart…'}
                  </button>
                )}
                {server.actions.canStop && (
                  <button
                    type="button"
                    disabled={busy}
                    onClick={() => onAction(server, 'stop')}
                    className="flex items-center gap-1.5 px-3 py-1.5 rounded-md bg-red-500/10 border border-red-500/30 text-red-400 text-xs font-semibold hover:bg-red-500/20 transition-colors disabled:cursor-not-allowed disabled:opacity-50"
                  >
                    <svg
                      className="w-3 h-3"
                      fill="currentColor"
                      viewBox="0 0 24 24"
                    >
                      <path d="M6 6h12v12H6z" />
                    </svg>
                    {pendingAction === 'stop' ? 'Stopping…' : 'Stop…'}
                  </button>
                )}
                {server.currentOperation && (
                  <span className="text-xs text-muted-foreground italic px-2">
                    Working…
                  </span>
                )}
                {server.actions.canDelete && (
                  <button
                    type="button"
                    disabled={busy}
                    onClick={() => setConfirmingDelete(true)}
                    className="p-1.5 rounded-md text-muted-foreground hover:text-red-400 hover:bg-secondary transition-colors disabled:cursor-not-allowed disabled:opacity-50"
                    title="Delete server"
                    aria-label={`Delete ${server.name}`}
                  >
                    <svg
                      className="w-4 h-4"
                      fill="none"
                      viewBox="0 0 24 24"
                      stroke="currentColor"
                      strokeWidth={2}
                    >
                      <path
                        strokeLinecap="round"
                        strokeLinejoin="round"
                        d="M19 7l-.867 12.142A2 2 0 0116.138 21H7.862a2 2 0 01-1.995-1.858L5 7m5 4v6m4-6v6m1-10V4a1 1 0 00-1-1h-4a1 1 0 00-1 1v3M4 7h16"
                      />
                    </svg>
                  </button>
                )}
              </>
            )}
            <Link
              to={`/my-servers/${server.id}`}
              className="px-3 py-1.5 rounded-md border border-primary/40 bg-primary/10 text-primary text-xs font-semibold hover:bg-primary/20 transition-colors"
              aria-label={`Open details of ${server.name}`}
            >
              Details
            </Link>
            <button
              type="button"
              onClick={() => setExpanded((value) => !value)}
              className="p-1.5 rounded-md text-muted-foreground hover:text-foreground hover:bg-secondary transition-colors"
              title={expanded ? 'Hide details' : 'Show details'}
              aria-expanded={expanded}
              aria-controls={detailsId}
            >
              <svg
                className={`w-4 h-4 transition-transform ${expanded ? 'rotate-90' : ''}`}
                fill="none"
                viewBox="0 0 24 24"
                stroke="currentColor"
                strokeWidth={2}
              >
                <path
                  strokeLinecap="round"
                  strokeLinejoin="round"
                  d="M9 5l7 7-7 7"
                />
              </svg>
            </button>
          </div>
        </div>
      </div>

      {(operation || expanded) && (
        <div
          id={detailsId}
          className="space-y-3 border-t border-border px-4 py-3"
        >
          {operation && (
            <ServerOperationProgress
              operation={operation}
              expanded={expanded}
            />
          )}
          {expanded && (
            <ServerMonitoringDetails monitoring={server.monitoring} />
          )}
        </div>
      )}
    </div>
  )
}
