import type {
  ServerDetailsDto,
  ServerFeatureDto,
} from '../../api/generated/models'
import type { DetailsNotice } from '../../pages/MyServersDetailsPage'
import { featuresOfKind } from '../../utils/server-features'
import { FeatureAccordion } from './FeatureAccordion'
import { MyServersModsSection } from './MyServersModsSection'
import { MyServersWorldsSection } from './MyServersWorldsSection'
import {
  GracefulShutdownPanel,
  KickPlayersPanel,
  ManagedConfigurationPanel,
  OperatorsPanel,
  PlayerMessagesPanel,
  ServerLogPanel,
  WhitelistPanel,
} from './ServerAdministrationPanels'

interface ManagedConfigProps {
  details: ServerDetailsDto
  onNotice: (notice: DetailsNotice) => void
  onOpenConfig: () => void
}

/**
 * Controls for the features this web app can operate, by registry key. The
 * list of features, their order and their support come from the backend;
 * this only maps a usable feature to its UI.
 */
function FeaturePanel({
  feature,
  ...props
}: ManagedConfigProps & { feature: ServerFeatureDto }) {
  switch (feature.key) {
    case 'player-kick':
      return <KickPlayersPanel details={props.details} />
    case 'whitelist':
      return <WhitelistPanel details={props.details} />
    case 'server-logs':
      return <ServerLogPanel details={props.details} />
    case 'player-messages':
      return <PlayerMessagesPanel details={props.details} />
    case 'operators':
      return <OperatorsPanel details={props.details} />
    case 'world-management':
      return (
        <MyServersWorldsSection
          details={props.details}
          onNotice={props.onNotice}
        />
      )
    case 'mod-management':
      return (
        <MyServersModsSection
          details={props.details}
          onNotice={props.onNotice}
        />
      )
    case 'managed-configuration':
      return (
        <ManagedConfigurationPanel
          details={props.details}
          onOpenConfig={props.onOpenConfig}
        />
      )
    case 'graceful-shutdown':
      return <GracefulShutdownPanel details={props.details} />
    default:
      return (
        <p className="text-sm text-muted-foreground">
          This feature is available for the server, but this version of the
          PlayVia web app has no controls for it yet.
        </p>
      )
  }
}

/**
 * Every management-type adapter feature of the database registry as its own
 * accordion, in the registry's display order. Unsupported features keep
 * their place, start collapsed and explain why when opened.
 */
export function MyServersManagedConfigSection(props: ManagedConfigProps) {
  const features = featuresOfKind(props.details.features, 'management')

  if (features.length === 0) {
    return (
      <p className="rounded-lg border border-border bg-card p-4 text-sm text-muted-foreground">
        This server&apos;s adapter registers no management features.
      </p>
    )
  }

  return (
    <div className="space-y-3" data-testid="managed-config">
      {features.map((feature) => (
        <FeatureAccordion key={feature.key} feature={feature}>
          <FeaturePanel feature={feature} {...props} />
        </FeatureAccordion>
      ))}
    </div>
  )
}
