import { useLocation, useNavigate } from 'react-router'
import type { ServerDefinitionDetailsDto } from '../../api/generated/models'
import { useRequireLogin } from '../../hooks/use-require-login'
import { useAuthStore } from '../../contexts/auth-store'

interface ServerDefinitionDescriptionSectionProps {
  serverDefinition: ServerDefinitionDetailsDto
}

export function ServerDefinitionDescriptionSection({
  serverDefinition,
}: ServerDefinitionDescriptionSectionProps) {
  const user = useAuthStore((state) => state.user)
  const location = useLocation()
  const navigate = useNavigate()
  const requireLogin = useRequireLogin()
  const deployable = serverDefinition.versions.some(
    (version) => version.isDeployable,
  )

  const handleCreateServer = () => {
    if (!requireLogin(location.pathname + location.search)) {
      return
    }

    navigate('/my-servers', {
      state: {
        createServer: {
          gameId: serverDefinition.gameId,
          serverDefinitionId: serverDefinition.id,
        },
      },
    })
  }

  return (
    <section className="relative mb-6 overflow-hidden rounded-xl border border-border bg-card">
      {serverDefinition.game.bannerImage && (
        <img
          src={serverDefinition.game.bannerImage}
          alt=""
          className="absolute inset-0 h-full w-full object-cover opacity-20"
        />
      )}
      <div className="absolute inset-0 bg-gradient-to-r from-background/95 via-background/85 to-background/60" />
      <div className="relative p-6 sm:p-8">
        <div className="mb-4 flex flex-wrap gap-2">
          <span
            className={`rounded border px-2 py-1 text-[10px] font-bold uppercase tracking-wider ${
              serverDefinition.publisherType === 'platform'
                ? 'border-accent/25 bg-accent/10 text-accent'
                : 'border-border bg-secondary text-secondary-foreground'
            }`}
          >
            {serverDefinition.publisherType === 'platform'
              ? 'PlayVia Official'
              : 'Community'}
          </span>
          <span className="rounded border border-status-running/25 bg-status-running/10 px-2 py-1 text-[10px] font-semibold uppercase tracking-wider text-status-running">
            {serverDefinition.status}
          </span>
          <span className="rounded border border-border bg-secondary px-2 py-1 text-[10px] font-semibold uppercase tracking-wider text-secondary-foreground">
            {serverDefinition.visibility}
          </span>
        </div>
        <div className="flex flex-col gap-5 lg:flex-row lg:items-end">
          <div className="min-w-0 flex-1">
            <p className="mb-1 text-sm font-medium text-primary">
              {serverDefinition.game.name}
            </p>
            <h1 className="font-display text-3xl font-extrabold text-foreground sm:text-4xl">
              {serverDefinition.name}
            </h1>
            <p className="mt-2 text-sm text-muted-foreground">
              Published by{' '}
              <strong className="text-card-foreground">
                {serverDefinition.publisher}
              </strong>
            </p>
            <p className="mt-4 max-w-3xl text-sm leading-relaxed text-secondary-foreground sm:text-base">
              {serverDefinition.description}
            </p>
          </div>
          <button
            type="button"
            onClick={handleCreateServer}
            disabled={!deployable}
            title={
              !deployable
                ? 'This definition is not currently deployable'
                : user
                  ? undefined
                  : 'Log in to create a server'
            }
            className={`flex-shrink-0 rounded-md px-5 py-2.5 text-sm font-semibold shadow-lg transition-colors disabled:cursor-not-allowed disabled:opacity-40 ${
              user
                ? 'bg-primary text-primary-foreground shadow-primary/25 hover:bg-primary/90'
                : 'border border-primary/25 bg-primary/10 text-primary/80 shadow-transparent hover:bg-primary/20'
            }`}
          >
            Create Server
          </button>
        </div>
      </div>
    </section>
  )
}
