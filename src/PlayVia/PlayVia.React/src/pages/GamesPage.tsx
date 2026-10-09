import { useState, useMemo } from 'react'
import { GAMES } from '../assets/mock/mockData'
import GameCard from '../components/Games/GameCard'

const GENRES = [
  'All',
  'Sandbox',
  'Survival',
  'PvP Survival',
  'FPS',
  'Factory Building',
  'Zombie Survival',
  'Action Sandbox',
]

export function GamesPage() {
  const [search, setSearch] = useState('')
  const [activeGenre, setActiveGenre] = useState('All')
  const [sort, setSort] = useState<'name' | 'players'>('name')

  const filtered = useMemo(() => {
    let list = GAMES.filter((g) => {
      const q = search.toLowerCase()
      const matchSearch =
        !q ||
        g.name.toLowerCase().includes(q) ||
        g.tags.some((t) => t.toLowerCase().includes(q)) ||
        g.genre.toLowerCase().includes(q)
      const matchGenre = activeGenre === 'All' || g.genre === activeGenre
      return matchSearch && matchGenre
    })
    list = [...list].sort((a, b) =>
      sort === 'name'
        ? a.name.localeCompare(b.name)
        : b.maxPlayers - a.maxPlayers,
    )
    return list
  }, [search, activeGenre, sort])

  const handleCreateServer = (gameId: string) => {
    console.log(`Create server for game ID: ${gameId}`)
  }

  return (
    <div className="flex-1 max-w-screen-2xl mx-auto w-full px-4 sm:px-6 py-6">
      {/* Page header */}
      <div className="mb-6">
        <h1 className="font-display font-bold text-3xl sm:text-4xl text-foreground">
          Game Library
        </h1>
        <p className="text-muted-foreground mt-1 text-sm sm:text-base">
          Choose from {GAMES.length} supported games. Spin up a server in
          seconds.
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
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Search games, tags, genres…"
            className="w-full pl-9 pr-4 py-2.5 bg-card border border-border rounded-lg text-sm text-foreground placeholder:text-muted-foreground focus:border-primary transition-colors"
          />
          {search && (
            <button
              onClick={() => setSearch('')}
              className="absolute right-3 top-1/2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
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
          onChange={(e) => setSort(e.target.value as 'name' | 'players')}
          className="bg-card border border-border rounded-lg px-3 py-2.5 text-sm text-foreground cursor-pointer sm:w-40"
        >
          <option value="name">Sort: Name</option>
          <option value="players">Sort: Max Players</option>
        </select>
      </div>

      {/* Genre filter chips */}
      <div className="flex gap-2 overflow-x-auto pb-2 mb-5 scrollbar-none">
        {GENRES.map((genre) => (
          <button
            key={genre}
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

      {/* Result count */}
      {search || activeGenre !== 'All' ? (
        <p className="text-xs text-muted-foreground mb-4">
          Showing {filtered.length} of {GAMES.length} games
        </p>
      ) : null}

      {/* Game grid */}
      {filtered.length > 0 ? (
        <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-5 xl:grid-cols-6 gap-4">
          {filtered.map((game) => (
            <GameCard
              key={game.id}
              game={game}
              onCreateServer={handleCreateServer}
            />
          ))}
        </div>
      ) : (
        <div className="flex flex-col items-center justify-center py-24 text-center">
          <div className="text-4xl mb-3 opacity-40">🎮</div>
          <p className="text-muted-foreground text-sm">
            No games match your search.
          </p>
          <button
            onClick={() => {
              setSearch('')
              setActiveGenre('All')
            }}
            className="mt-3 text-primary text-sm hover:underline"
          >
            Clear filters
          </button>
        </div>
      )}
    </div>
  )
}
