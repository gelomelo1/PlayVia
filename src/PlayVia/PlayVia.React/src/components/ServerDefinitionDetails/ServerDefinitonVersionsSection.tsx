import { useLocation, useNavigate } from 'react-router'
import type { ServerDefinitionDetailsDto } from '../../api/generated/models'
import { useAuthStore } from '../../contexts/auth-store'
import { useRequireLogin } from '../../hooks/use-require-login'
import { ServerDefinitionVersionCard } from './ServerDefinitionVersionCard'

interface ServerDefinitionVersionsSectionProps {
  serverDefinition: ServerDefinitionDetailsDto
}

export function ServerDefinitionVersionsSection({
  serverDefinition,
}: ServerDefinitionVersionsSectionProps) {
  const user = useAuthStore((state) => state.user)
  const location = useLocation()
  const navigate = useNavigate()
  const requireLogin = useRequireLogin()
  const recommendedVersion = serverDefinition.versions.find(
    (version) => version.status === 'published' && version.isDeployable,
  )

  const handleCreateVersion = (versionId: string) => {
    const version = serverDefinition.versions.find(
      (item) => item.id === versionId,
    )
    if (
      !version?.isDeployable ||
      !requireLogin(location.pathname + location.search)
    ) {
      return
    }

    navigate('/my-servers', {
      state: {
        createServer: {
          gameId: serverDefinition.gameId,
          serverDefinitionId: serverDefinition.id,
          versionId: version.id,
        },
      },
    })
  }

  return (
    <section>
      <div className="mb-4">
        <p className="text-xs uppercase tracking-[0.18em] text-primary font-semibold mb-1">
          Release history
        </p>
        <h2 className="font-display font-bold text-2xl text-foreground">
          Available Versions
        </h2>
      </div>
      <div className="space-y-3">
        {serverDefinition.versions.length > 0 ? (
          serverDefinition.versions.map((version) => (
            <ServerDefinitionVersionCard
              key={version.id}
              isAuthenticated={!!user}
              recommended={version.id === recommendedVersion?.id}
              version={version}
              onCreateVersion={handleCreateVersion}
            />
          ))
        ) : (
          <p className="text-sm text-muted-foreground">
            No deployable versions are currently available.
          </p>
        )}
      </div>
    </section>
  )
}
