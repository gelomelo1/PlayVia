import type { ServerDetailsDto } from '../../api/generated/models'
import type { DetailsNotice } from '../../pages/MyServersDetailsPage'
import { findFeature } from './features'
import { MyServersCommandLineSection } from './MyServersCommandLineSection'
import { MyServersGameServerCommandLineSection } from './MyServersGameServerCommandLineSection'
import { MyServersManagedConfigSection } from './MyServersManagedConfigSection'

export function MyServersManagementSection({
  details,
  onNotice,
}: {
  details: ServerDetailsDto
  onNotice: (notice: DetailsNotice) => void
}) {
  return (
    <div className="space-y-5">
      <MyServersGameServerCommandLineSection
        serverId={details.server.id}
        feature={findFeature(details.features, 'game-commands')}
      />
      <MyServersCommandLineSection
        feature={findFeature(details.features, 'container-cli')}
      />
      <MyServersManagedConfigSection
        serverId={details.server.id}
        busy={details.server.currentOperation !== null}
        onNotice={onNotice}
      />
    </div>
  )
}
