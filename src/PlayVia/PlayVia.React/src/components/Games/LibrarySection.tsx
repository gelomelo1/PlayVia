import { useMemo, useState } from 'react'
import { useGetApiGames } from '../../api/generated'
import { useRequireLogin } from '../../hooks/use-require-login'
import GameCard from './GameCard'
import { useNavigate } from 'react-router'

const GRID_CLASSES =
  'grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-5 xl:grid-cols-6 gap-4'

export function LibrarySection() {
  const requireLogin = useRequireLogin()
  const navigate = useNavigate()
  const [search, setSearch] = useState('')
  const [activeGenre, setActiveGenre] = useState('All')
  const [sort, setSort] = useState<'name' | 'definitions'>('name')
  const { data: games = [], isPending, isError, refetch } = useGetApiGames()

  const genres = useMemo(
    () => [
      'All',
      ...new Set(
        games
          .map((game) => game.genre)
          .filter((genre) => genre.trim().length > 0),
      ),
    ],
    [games],
  )

  const filtered = useMemo(() => {
    const query = search.trim().toLowerCase()
    const filteredGames = games.filter((game) => {
      const matchSearch =
        !query ||
        game.name.toLowerCase().includes(query) ||
        game.tags.some((tag) => tag.toLowerCase().includes(query)) ||
        game.genre.toLowerCase().includes(query)
      const matchGenre = activeGenre === 'All' || game.genre === activeGenre
      return matchSearch && matchGenre
    })

    return filteredGames.sort((a, b) =>
      sort === 'name'
        ? a.name.localeCompare(b.name)
        : Number(b.officialDefinitionCount) +
          Number(b.communityDefinitionCount) -
          (Number(a.officialDefinitionCount) +
            Number(a.communityDefinitionCount)),
    )
  }, [games, search, activeGenre, sort])

  const handleCreateServer = (gameId: string) => {
    const destination = `/games/${gameId}`
    if (!requireLogin(destination)) {
      return
    }
    navigate(destination)
  }

  const handleSelectGame = (gameId: string) => {
    navigate(`/games/${gameId}`)
  }

  return (
    <>
      {/* Page header */}
      <div className="mb-6">
        <h1 className="font-display font-bold text-3xl sm:text-4xl text-foreground">
          Game Library
        </h1>
        <p className="text-muted-foreground mt-1 text-sm sm:text-base">
          {isPending ? (
            <>
              <span
                aria-label="Loading game count"
                className="inline-block h-4 w-6 animate-pulse rounded bg-secondary align-middle"
              />{' '}
              supported games. Spin up a server in seconds.
            </>
          ) : isError ? (
            'Game count unavailable. Spin up a server in seconds.'
          ) : (
            `Choose from ${games.length} supported games. Spin up a server in seconds.`
          )}
        </p>
      </div>

      {/* Search + controls */}
      <div className="flex flex-col sm:flex-row gap-3 mb-5">
        <div className="relative flex-1">
          <svg
            className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-muted-foreground"
            fill="none"
            viewBox="0 0 24 24"
            stroke="currentColor"
            strokeWidth={2}
          >
            <path
              strokeLinecap="round"
              strokeLinejoin="round"
              d="M21 21l-6-6m2-5a7 7 0 11-14 0 7 7 0 0114 0z"
            />
          </svg>
          <input
            type="text"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            placeholder="Search games, tags, genres…"
            className="w-full pl-9 pr-4 py-2.5 bg-card border border-border rounded-lg text-sm text-foreground placeholder:text-muted-foreground focus:border-primary transition-colors"
          />
          {search && (
            <button
              type="button"
              onClick={() => setSearch('')}
              className="absolute right-3 top-1/2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
              aria-label="Clear search"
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
                  d="M6 18L18 6M6 6l12 12"
                />
              </svg>
            </button>
          )}
        </div>
        <select
          value={sort}
          onChange={(event) =>
            setSort(event.target.value as 'name' | 'definitions')
          }
          className="bg-card border border-border rounded-lg px-3 py-2.5 text-sm text-foreground cursor-pointer sm:w-40"
          aria-label="Sort games"
        >
          <option value="name">Sort: Name</option>
          <option value="definitions">Sort: Definitions</option>
        </select>
      </div>

      {/* Genre filter chips */}
      {isPending ? (
        <div
          className="flex gap-2 overflow-hidden pb-2 mb-5"
          aria-label="Loading genres"
        >
          {[16, 20, 14, 18].map((width, index) => (
            <span
              key={index}
              className="h-7 flex-shrink-0 animate-pulse rounded-full bg-secondary"
              style={{ width: `${width * 4}px` }}
            />
          ))}
        </div>
      ) : (
        <div className="flex gap-2 overflow-x-auto pb-2 mb-5 scrollbar-none">
          {genres.map((genre) => (
            <button
              key={genre}
              type="button"
              onClick={() => setActiveGenre(genre)}
              className={`flex-shrink-0 px-3 py-1.5 rounded-full text-xs font-medium border transition-colors ${
                activeGenre === genre
                  ? 'bg-primary text-primary-foreground border-primary'
                  : 'bg-card text-muted-foreground border-border hover:border-primary/50 hover:text-secondary-foreground'
              }`}
            >
              {genre}
            </button>
          ))}
        </div>
      )}

      {/* Result count */}
      {isPending && (search || activeGenre !== 'All') ? (
        <span
          className="mb-4 inline-block h-3 w-32 animate-pulse rounded bg-secondary"
          aria-label="Loading game result count"
        />
      ) : !isPending && !isError && (search || activeGenre !== 'All') ? (
        <p className="text-xs text-muted-foreground mb-4">
          Showing {filtered.length} of {games.length} games
        </p>
      ) : null}

      {/* Game grid */}
      {isPending ? (
        <div className={GRID_CLASSES} role="status" aria-label="Loading games">
          {Array.from({ length: 6 }, (_, index) => (
            <GameCardSkeleton key={index} />
          ))}
        </div>
      ) : isError ? (
        <div
          className="flex flex-col items-center justify-center py-24 text-center"
          role="alert"
        >
          <p className="text-muted-foreground text-sm">
            The game catalog could not be loaded.
          </p>
          <button
            type="button"
            onClick={() => void refetch()}
            className="mt-3 text-primary text-sm hover:underline"
          >
            Try again
          </button>
        </div>
      ) : filtered.length > 0 ? (
        <div className={GRID_CLASSES}>
          {filtered.map((game) => (
            <GameCard
              key={game.id}
              game={game}
              onCreateServer={handleCreateServer}
              onSelectGame={handleSelectGame}
            />
          ))}
        </div>
      ) : (
        <div className="flex flex-col items-center justify-center py-24 text-center">
          <div className="text-4xl mb-3 opacity-40">🎮</div>
          <p className="text-muted-foreground text-sm">
            {games.length === 0
              ? 'No games are available yet.'
              : 'No games match your search.'}
          </p>
          {games.length > 0 && (search || activeGenre !== 'All') && (
            <button
              type="button"
              onClick={() => {
                setSearch('')
                setActiveGenre('All')
              }}
              className="mt-3 text-primary text-sm hover:underline"
            >
              Clear filters
            </button>
          )}
        </div>
      )}
    </>
  )
}

function GameCardSkeleton() {
  return (
    <article
      className="flex flex-col overflow-hidden rounded-lg border border-border bg-card"
      aria-hidden="true"
    >
      <div className="aspect-[3/4] animate-pulse bg-secondary" />
      <div className="flex flex-1 flex-col gap-2 p-3">
        <div className="h-5 w-3/4 animate-pulse rounded bg-secondary" />
        <div className="space-y-1">
          <div className="h-3 w-full animate-pulse rounded bg-secondary" />
          <div className="h-3 w-4/5 animate-pulse rounded bg-secondary" />
        </div>
        <div className="flex gap-1">
          <div className="h-4 w-12 animate-pulse rounded bg-secondary" />
          <div className="h-4 w-16 animate-pulse rounded bg-secondary" />
          <div className="h-4 w-10 animate-pulse rounded bg-secondary" />
        </div>
        <div className="h-4 w-1/2 animate-pulse rounded bg-secondary" />
        <div className="mt-auto h-9 w-full animate-pulse rounded-md bg-secondary" />
      </div>
    </article>
  )
}
