import type { ServerCardDto } from '../../api/generated/models'
import { useCreateServerNavigation } from '../../hooks/use-create-server-navigation'
import { ServerCard, type ServerAction } from './ServerCard'

interface MyServersServerListSectionProps {
  servers: ServerCardDto[]
  pendingActions: Record<string, ServerAction | undefined>
  onAction: (server: ServerCardDto, action: ServerAction) => void
}

export function MyServersServerListSection({
  servers,
  pendingActions,
  onAction,
}: MyServersServerListSectionProps) {
  const navigateToCreateServer = useCreateServerNavigation()

  const handleCreateServer = () => {
    navigateToCreateServer()
  }

  return (
    <>
      {servers.length > 0 ? (
        <div className="space-y-3">
          {servers.map((server) => (
            <ServerCard
              key={server.id}
              server={server}
              pendingAction={pendingActions[server.id]}
              onAction={onAction}
            />
          ))}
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
    </>
  )
}
