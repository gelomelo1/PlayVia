import type { ReactNode } from 'react'
import { useCreateServerNavigation } from '../../hooks/use-create-server-navigation'

interface MyServersPageHeaderSectionProps {
  /** Null while the first load is in progress. */
  totalServers: number | null
  runningServers: number | null
  actions?: ReactNode
}

export function MyServersPageHeaderSection({
  totalServers,
  runningServers,
  actions,
}: MyServersPageHeaderSectionProps) {
  const navigateToCreateServer = useCreateServerNavigation()

  const handleCreateServer = () => {
    navigateToCreateServer()
  }

  return (
    <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 mb-6">
      <div>
        <h1 className="font-display font-bold text-3xl sm:text-4xl text-foreground">
          My Servers
        </h1>
        <p className="text-muted-foreground mt-1 text-sm">
          {totalServers === null || runningServers === null
            ? 'Loading your servers…'
            : `${totalServers} server${totalServers !== 1 ? 's' : ''} · ${runningServers} running`}
        </p>
      </div>
      <div className="flex flex-wrap items-center gap-2 self-start sm:self-auto">
        {actions}
        <button
          onClick={handleCreateServer}
          className="flex items-center gap-2 rounded-md bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground shadow-lg shadow-primary/20 transition-colors hover:bg-primary/90"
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
    </div>
  )
}
