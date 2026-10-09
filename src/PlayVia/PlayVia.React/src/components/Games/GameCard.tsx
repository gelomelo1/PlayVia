import type { Game } from '../../assets/mock/mockData'

interface GameCardProps {
  game: Game
  onCreateServer: (gameId: string) => void
}

export default function GameCard({ game, onCreateServer }: GameCardProps) {
  return (
    <div className="group flex flex-col bg-card border border-border rounded-lg overflow-hidden hover:border-primary/40 transition-all hover:shadow-xl hover:shadow-primary/10 hover:-translate-y-0.5">
      {/* Cover image */}
      <div className="relative aspect-[3/4] overflow-hidden bg-secondary">
        <img
          src={game.coverImage}
          alt={game.name}
          className="w-full h-full object-cover group-hover:scale-105 transition-transform duration-500"
          loading="lazy"
        />
        {/* Gradient overlay */}
        <div className="absolute inset-0 bg-gradient-to-t from-card via-transparent to-transparent opacity-80" />

        {/* Genre badge top-right */}
        <div className="absolute top-2 right-2">
          <span className="text-[10px] font-mono font-semibold uppercase tracking-wider px-1.5 py-0.5 rounded bg-background/80 backdrop-blur-sm text-muted-foreground border border-border/50">
            {game.genre}
          </span>
        </div>

        {/* Max players bottom-left */}
        <div className="absolute bottom-2 left-2">
          <span className="text-[10px] font-mono text-muted-foreground flex items-center gap-1">
            <svg
              className="w-3 h-3"
              fill="none"
              viewBox="0 0 24 24"
              stroke="currentColor"
              strokeWidth={2}
            >
              <path
                strokeLinecap="round"
                strokeLinejoin="round"
                d="M17 20h5v-2a3 3 0 00-5.356-1.857M17 20H7m10 0v-2c0-.656-.126-1.283-.356-1.857M7 20H2v-2a3 3 0 015.356-1.857M7 20v-2c0-.656.126-1.283.356-1.857m0 0a5.002 5.002 0 019.288 0M15 7a3 3 0 11-6 0 3 3 0 016 0z"
              />
            </svg>
            Up to {game.maxPlayers.toLocaleString()}
          </span>
        </div>
      </div>

      {/* Info */}
      <div className="flex flex-col flex-1 p-3 gap-2">
        <div>
          <h3 className="font-display font-bold text-base text-foreground leading-tight">
            {game.name}
          </h3>
          <p className="text-xs text-muted-foreground mt-1 leading-relaxed line-clamp-2">
            {game.description}
          </p>
        </div>

        {/* Tags */}
        <div className="flex flex-wrap gap-1">
          {game.tags.slice(0, 3).map((tag) => (
            <span
              key={tag}
              className="text-[10px] px-1.5 py-0.5 rounded bg-secondary text-secondary-foreground border border-border/60"
            >
              {tag}
            </span>
          ))}
        </div>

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
          <span className="font-mono">{game.versions[0]}</span>
          {game.versions.length > 1 && (
            <span className="text-muted-foreground/60">
              +{game.versions.length - 1} more
            </span>
          )}
        </div>

        {/* CTA */}
        <button
          onClick={() => onCreateServer(game.id)}
          className="mt-auto w-full py-2 rounded-md bg-primary/10 border border-primary/30 text-primary text-sm font-semibold hover:bg-primary hover:text-primary-foreground transition-all group-hover:border-primary/60"
        >
          Create Server
        </button>
      </div>
    </div>
  )
}
