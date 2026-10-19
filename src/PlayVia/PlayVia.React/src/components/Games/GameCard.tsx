import type { GameSummaryDto } from '../../api/generated/models'
import { useAuthStore } from '../../contexts/auth-store'
import AttributeChip from '../Common/AttributeChip'

interface GameCardProps {
  game: GameSummaryDto
  onCreateServer: (gameId: string) => void
  onSelectGame: (gameId: string) => void
}

export default function GameCard({
  game,
  onCreateServer,
  onSelectGame,
}: GameCardProps) {
  const user = useAuthStore((state) => state.user)

  return (
    <article
      role="link"
      tabIndex={0}
      onClick={() => onSelectGame?.(game.id)}
      onKeyDown={(event) => {
        if (event.key === 'Enter' || event.key === ' ') onSelectGame?.(game.id)
      }}
      className="group flex flex-col bg-card border border-border rounded-lg overflow-hidden hover:border-primary/50 transition-all hover:shadow-xl hover:shadow-primary/10 hover:-translate-y-0.5 cursor-pointer"
    >
      {/* Cover image */}
      <div className="relative aspect-[3/4] overflow-hidden bg-secondary">
        {game.coverImage ? (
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
        {/* Gradient overlay */}
        <div className="absolute inset-0 bg-gradient-to-t from-card via-transparent to-transparent opacity-80" />

        {/* Genre badge top-right */}
        <div className="absolute top-2 right-2">
          <span className="text-[10px] font-mono font-semibold uppercase tracking-wider px-1.5 py-0.5 rounded bg-background/80 backdrop-blur-sm text-muted-foreground border border-border/50">
            {game.genre || 'Genre unavailable'}
          </span>
        </div>

        {/* Server definition counts */}
        <div className="absolute bottom-2 left-2 right-2 flex flex-wrap gap-1">
          <AttributeChip
            title={`PlayVia Official · ${game.officialDefinitionCount}`}
            foregroundColor="text-accent"
            backgroundColor="bg-accent/10"
            outlineColor="border-accent/25"
            size="sm"
          />
          <AttributeChip
            title={`Community · ${game.communityDefinitionCount}`}
            foregroundColor="text-secondary-foreground"
            backgroundColor="bg-secondary"
            outlineColor="border-border"
            size="sm"
          />
        </div>
      </div>

      {/* Info */}
      <div className="flex flex-col flex-1 p-3 gap-2">
        <div>
          <h3 className="font-display font-bold text-base text-foreground leading-tight">
            {game.name || 'Game metadata unavailable'}
          </h3>
          <p className="text-xs text-muted-foreground mt-1 leading-relaxed line-clamp-2">
            {game.description || 'Description unavailable.'}
          </p>
        </div>

        {/* Tags */}
        <div className="flex flex-wrap gap-1">
          {(game.tags ?? []).slice(0, 3).map((tag) => (
            <span
              key={tag}
              className="text-[10px] px-1.5 py-0.5 rounded bg-secondary text-secondary-foreground border border-border/60"
            >
              {tag}
            </span>
          ))}
        </div>

        {/* Supported game versions */}
        {game.supportedGameVersions.length > 0 && (
          <div className="flex items-center gap-1.5 text-xs text-muted-foreground">
            <span className="font-medium">Supports</span>
            <span className="font-mono">{game.supportedGameVersions[0]}</span>
            {game.supportedGameVersions.length > 1 && (
              <span className="text-muted-foreground/60">
                +{game.supportedGameVersions.length - 1} more
              </span>
            )}
          </div>
        )}

        {/* Version */}
        <div className="flex items-center gap-1.5 text-xs text-muted-foreground">
          <svg
            className="w-3 h-3 flex-shrink-0"
            fill="none"
            viewBox="0 0 24 24"
            stroke="currentColor"
            strokeWidth={2}
          >
            <path
              strokeLinecap="round"
              strokeLinejoin="round"
              d="M7 7h.01M7 3h5c.512 0 1.024.195 1.414.586l7 7a2 2 0 010 2.828l-7 7a2 2 0 01-2.828 0l-7-7A1.994 1.994 0 013 12V7a4 4 0 014-4z"
            />
          </svg>
          <span className="font-mono">
            {game.versions[0] || 'No published versions'}
          </span>
          {game.versions.length > 1 && (
            <span className="text-muted-foreground/60">
              +{game.versions.length - 1} more
            </span>
          )}
        </div>

        {/* CTA */}
        <button
          type="button"
          onClick={(event) => {
            event.stopPropagation()
            onCreateServer?.(game.id)
          }}
          title={!user ? 'Log in to create a server' : undefined}
          className={`mt-auto w-full rounded-md border py-2 text-sm font-semibold transition-all ${
            user
              ? 'border-primary/30 bg-primary/10 text-primary hover:bg-primary hover:text-primary-foreground group-hover:border-primary/60'
              : 'border-border bg-secondary/70 text-muted-foreground hover:border-primary/30 hover:text-secondary-foreground'
          }`}
        >
          Create Server
        </button>
      </div>
    </article>
  )
}
