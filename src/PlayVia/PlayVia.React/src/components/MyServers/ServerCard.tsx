import type { GameSummaryDto } from '../../api/generated/models'
import type { Server } from '../../assets/mock/mockData'
import ProviderBadge from '../Common/ProviderBadge'
import StatusBadge from '../Common/StatusBadge'

interface ServerCardProps {
  server: Server
  game?: GameSummaryDto
  onSelect: (id: string) => void
  onToggle: (id: string) => void
}

export function ServerCard({
  server,
  game,
  onSelect,
  onToggle,
}: ServerCardProps) {
  const canStart = server.status === 'stopped' || server.status === 'error'
  const canStop = server.status === 'running'
  const busy = ['starting', 'stopping', 'deploying'].includes(server.status)

  return (
    <div
      className="group flex flex-col sm:flex-row bg-card border border-border rounded-lg overflow-hidden hover:border-primary/40 transition-all hover:shadow-lg hover:shadow-primary/10 cursor-pointer"
      onClick={() => onSelect(server.id)}
    >
      {/* Game art strip */}
      <div className="relative w-full sm:w-28 h-24 sm:h-auto flex-shrink-0 overflow-hidden bg-secondary">
        {game?.coverImage ? (
          <img
            src={game.coverImage}
            alt={game.name}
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
        {/* Name + game */}
        <div className="flex-1 min-w-0">
          <h3 className="font-display font-bold text-base text-foreground truncate">
            {server.name}
          </h3>
          <p className="text-xs text-muted-foreground mt-0.5">
            {game?.name || server.gameId || 'Game metadata unavailable'} · v
            {server.version}
          </p>

          <div className="flex flex-wrap items-center gap-2 mt-2">
            <StatusBadge status={server.status} size="sm" />
            <ProviderBadge
              provider={server.provider}
              region={server.region}
              size="sm"
            />
          </div>
        </div>

        {/* Stats */}
        <div className="hidden lg:flex flex-col items-end gap-1 flex-shrink-0 text-right">
          {server.status === 'running' && (
            <span className="text-xs text-muted-foreground font-mono">
              {server.players.current}/{server.players.max} players
            </span>
          )}
          {server.uptime && (
            <span className="text-xs text-muted-foreground font-mono">
              Up {server.uptime}
            </span>
          )}
          {server.monthlyCost !== undefined && server.monthlyCost > 0 && (
            <span className="text-xs text-muted-foreground font-mono">
              ~${server.monthlyCost.toFixed(2)}/mo
            </span>
          )}
          {server.monthlyCost === 0 && (
            <span className="text-xs text-status-running font-mono">
              Free (Local)
            </span>
          )}
        </div>

        {/* Actions */}
        <div
          className="flex items-center gap-2 flex-shrink-0"
          onClick={(e) => e.stopPropagation()}
        >
          {canStart && (
            <button
              onClick={() => onToggle(server.id)}
              className="flex items-center gap-1.5 px-3 py-1.5 rounded-md bg-status-running/10 border border-status-running/30 text-status-running text-xs font-semibold hover:bg-status-running/20 transition-colors"
            >
              <svg className="w-3 h-3" fill="currentColor" viewBox="0 0 24 24">
                <path d="M8 5v14l11-7z" />
              </svg>
              Start
            </button>
          )}
          {canStop && (
            <button
              onClick={() => onToggle(server.id)}
              className="flex items-center gap-1.5 px-3 py-1.5 rounded-md bg-red-500/10 border border-red-500/30 text-red-400 text-xs font-semibold hover:bg-red-500/20 transition-colors"
            >
              <svg className="w-3 h-3" fill="currentColor" viewBox="0 0 24 24">
                <path d="M6 6h12v12H6z" />
              </svg>
              Stop
            </button>
          )}
          {busy && (
            <span className="text-xs text-muted-foreground italic px-2">
              Working…
            </span>
          )}
          <button
            onClick={() => onSelect(server.id)}
            className="p-1.5 rounded-md text-muted-foreground hover:text-foreground hover:bg-secondary transition-colors"
            title="View details"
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
                d="M9 5l7 7-7 7"
              />
            </svg>
          </button>
        </div>
      </div>
    </div>
  )
}
