import type { ServerFeatureDto } from '../../api/generated/models'
import { FeatureNotice } from './FeatureNotice'

/**
 * Container command line. PlayVia deliberately exposes no container or host
 * shell, so this section only explains the registered feature's status.
 */
export function MyServersCommandLineSection({
  feature,
}: {
  feature: ServerFeatureDto | undefined
}) {
  return (
    <div className="rounded-lg border border-border bg-card p-4">
      <h3 className="font-display text-base font-semibold text-foreground">
        Container command line
      </h3>
      <p className="mb-3 text-xs text-muted-foreground">
        Direct shell access to the server container is not offered. Game
        commands go through the game server console above.
      </p>
      <FeatureNotice
        feature={
          feature ?? {
            key: 'container-cli',
            name: 'Container command line',
            description: '',
            category: 'administration',
            availability: 'comingSoon',
            reason: 'PlayVia exposes no container or host shell.',
            unit: '',
            requiresRunningServer: false,
          }
        }
      />
    </div>
  )
}
