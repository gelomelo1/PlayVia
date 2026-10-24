import { useGetApiGames } from '../api/generated'
import { SERVERS } from '../assets/mock/mockData'
import { ServerCard } from '../components/MyServers/ServerCard'
import { useCreateServerNavigation } from '../hooks/use-create-server-navigation'

export function MyServersPage() {
  const navigateToCreateServer = useCreateServerNavigation()
  const { data: games = [] } = useGetApiGames()
  const running = SERVERS.filter((s) => s.status === 'running').length

  const handleCreateServer = () => {
    navigateToCreateServer()
  }

  const handleSelectServer = (id: string) => {
    console.log(`Select server ${id}`)
  }

  const handleToggleStatus = (id: string) => {
    console.log(`Toggle status for server ${id}`)
  }

  return (
    <div className="flex-1 max-w-screen-2xl mx-auto w-full px-4 sm:px-6 py-6">
      {/* Page header */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 mb-6">
        <div>
          <h1 className="font-display font-bold text-3xl sm:text-4xl text-foreground">
            My Servers
          </h1>
          <p className="text-muted-foreground mt-1 text-sm">
            {SERVERS.length} server{SERVERS.length !== 1 ? 's' : ''} · {running}{' '}
            running
          </p>
        </div>
        <button
          onClick={handleCreateServer}
          className="flex items-center gap-2 rounded-md bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground shadow-lg shadow-primary/20 transition-colors hover:bg-primary/90 self-start sm:self-auto"
        >
          <svg
            className="w-4 h-4"
            fill="none"
            viewBox="0 0 24 24"
            stroke="currentColor"
            strokeWidth={2.5}
          >
            <path
              strokeLinecap="round"
              strokeLinejoin="round"
              d="M12 4v16m8-8H4"
            />
          </svg>
          New Server
        </button>
      </div>

      {/* Summary stats */}
      <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 mb-6">
        {[
          {
            label: 'Total Servers',
            value: SERVERS.length.toString(),
            sub: 'across all providers',
          },
          {
            label: 'Running',
            value: running.toString(),
            sub: `${SERVERS.length - running} offline`,
            accent: true,
          },
          {
            label: 'Total Players',
            value: SERVERS.reduce(
              (a, s) => a + s.players.current,
              0,
            ).toString(),
            sub: 'online now',
          },
          {
            label: 'Est. Monthly',
            value: `$${SERVERS.reduce((a, s) => a + (s.monthlyCost ?? 0), 0).toFixed(2)}`,
            sub: 'across all servers',
          },
        ].map((stat) => (
          <div
            key={stat.label}
            className="bg-card border border-border rounded-lg px-4 py-3"
          >
            <p className="text-xs text-muted-foreground uppercase tracking-wider font-medium">
              {stat.label}
            </p>
            <p
              className={`font-display font-bold text-2xl mt-1 ${stat.accent ? 'text-status-running' : 'text-foreground'}`}
            >
              {stat.value}
            </p>
            <p className="text-xs text-muted-foreground mt-0.5">{stat.sub}</p>
          </div>
        ))}
      </div>

      {/* Server list */}
      {SERVERS.length > 0 ? (
        <div className="space-y-3">
          {SERVERS.map((server) => {
            const game = games.find(
              (candidate) => candidate.id === server.gameId,
            )
            return (
              <ServerCard
                key={server.id}
                server={server}
                game={game}
                onSelect={handleSelectServer}
                onToggle={handleToggleStatus}
              />
            )
          })}
        </div>
      ) : (
        <div className="flex flex-col items-center justify-center py-24 text-center">
          <div className="w-16 h-16 rounded-full bg-secondary border border-border flex items-center justify-center mb-4">
            <svg
              className="w-8 h-8 text-muted-foreground"
              fill="none"
              viewBox="0 0 24 24"
              stroke="currentColor"
              strokeWidth={1.5}
            >
              <path
                strokeLinecap="round"
                strokeLinejoin="round"
                d="M5 12h14M12 5l7 7-7 7"
              />
            </svg>
          </div>
          <h3 className="font-display font-semibold text-lg text-foreground mb-1">
            No servers yet
          </h3>
          <p className="text-muted-foreground text-sm mb-4">
            Create your first server to get started.
          </p>
          <button
            onClick={handleCreateServer}
            className="rounded-md bg-primary px-5 py-2.5 text-sm font-semibold text-primary-foreground transition-colors hover:bg-primary/90"
          >
            Create a Server
          </button>
        </div>
      )}
    </div>
  )
}
