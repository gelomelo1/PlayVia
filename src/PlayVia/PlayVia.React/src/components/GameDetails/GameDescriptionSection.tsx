import { useLocation, useNavigate } from 'react-router'
import type { GameDetailsDto } from '../../api/generated/models'
import { useAuthStore } from '../../contexts/auth-store'
import { useRequireLogin } from '../../hooks/use-require-login'

interface GameDescriptionSectionProps {
  game: GameDetailsDto
}

export function GameDescriptionSection({ game }: GameDescriptionSectionProps) {
  const { user } = useAuthStore()
  const location = useLocation()
  const navigate = useNavigate()
  const requireLogin = useRequireLogin()

  const handleCreateServer = (gameId: string) => {
    if (!requireLogin(location.pathname)) {
      return
    }

    const definitions = document.getElementById('server-definitions')
    if (definitions) {
      definitions.scrollIntoView({ behavior: 'smooth', block: 'start' })
      return
    }

    navigate(`/games/${gameId}#server-definitions`)
  }

  return (
    <section className="relative rounded-xl overflow-hidden border border-border bg-card min-h-72 mb-8">
      {game.bannerImage && (
        <img
          src={game.bannerImage}
          alt=""
          className="absolute inset-0 w-full h-full object-cover opacity-45"
        />
      )}
      <div className="absolute inset-0 bg-gradient-to-r from-background via-background/85 to-background/20" />
      <div className="absolute inset-0 bg-gradient-to-t from-background/90 via-transparent to-transparent" />
      <div className="relative flex flex-col sm:flex-row items-start sm:items-end gap-5 p-6 sm:p-8 min-h-72">
        {game.coverImage ? (
          <img
            src={game.coverImage}
            alt={`${game.name} cover`}
            className="w-28 sm:w-36 aspect-[3/4] object-cover rounded-lg border border-white/10 shadow-2xl"
          />
        ) : (
          <div
            role="img"
            aria-label="Cover art unavailable"
            className="w-28 sm:w-36 aspect-[3/4] rounded-lg border border-white/10 bg-secondary shadow-2xl"
          />
        )}
        <div className="flex-1 min-w-0">
          <div className="flex flex-wrap gap-2 mb-3">
            {(game.tags ?? []).map((tag) => (
              <span
                key={tag}
                className="text-[10px] uppercase tracking-wider px-2 py-1 rounded bg-background/70 border border-border text-secondary-foreground"
              >
                {tag}
              </span>
            ))}
          </div>
          <h1 className="font-display font-extrabold text-3xl sm:text-5xl text-foreground">
            {game.name || 'Game metadata unavailable'}
          </h1>
          <p className="mt-3 max-w-2xl text-sm sm:text-base text-card-foreground leading-relaxed">
            {game.description || 'Description unavailable.'}
          </p>
          <div className="flex flex-wrap items-center gap-4 mt-4 text-xs text-muted-foreground">
            <span>
              <strong className="text-foreground">
                {game.genre || 'Genre unavailable'}
              </strong>{' '}
              genre
            </span>
            <span>
              <strong className="text-foreground">
                {(game.officialDefinitionCount ?? 0) +
                  (game.communityDefinitionCount ?? 0)}
              </strong>{' '}
              server definitions
            </span>
          </div>
        </div>
        <button
          onClick={() => handleCreateServer(game.id)}
          title={!user ? 'Log in to create a server' : undefined}
          className={`flex-shrink-0 px-5 py-2.5 rounded-md bg-primary text-primary-foreground text-sm font-semibold shadow-lg transition-colors shadow-primary/25
            ${
              user
                ? 'bg-primary text-primary-foreground shadow-primary/20 hover:bg-primary/90'
                : 'border border-primary/25 bg-primary/10 text-primary/80 shadow-transparent hover:bg-primary/20'
            }`}
        >
          Create a Server
        </button>
      </div>
    </section>
  )
}
