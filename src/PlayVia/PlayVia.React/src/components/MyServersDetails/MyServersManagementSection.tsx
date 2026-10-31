import type { ServerDetailsDto } from '../../api/generated/models'
import {
  MANAGEMENT_TABS,
  type ManagementTab,
} from '../../constants/server-details-tabs'
import type { DetailsNotice } from '../../types/server-details'
import { featuresOfKind } from '../../utils/server-features'
import { MyServersCommandLineSection } from './MyServersCommandLineSection'
import { MyServersFileManagerSection } from './MyServersFileManagerSection'
import { MyServersGameServerCommandLineSection } from './MyServersGameServerCommandLineSection'
import { MyServersManagedConfigSection } from './MyServersManagedConfigSection'

/**
 * Command Line CLI and File Manager (container runtime), Game Server Console
 * (adapter console) and Managed Config (every other adapter feature), always
 * in this order. Unavailable capabilities keep their subtab and explain
 * themselves.
 */
export function MyServersManagementSection({
  details,
  active,
  onChange,
  onNotice,
  onOpenConfig,
}: {
  details: ServerDetailsDto
  active: ManagementTab
  onChange: (tab: ManagementTab) => void
  onNotice: (notice: DetailsNotice) => void
  onOpenConfig: () => void
}) {
  return (
    <div>
      <div
        role="tablist"
        aria-label="Management"
        className="mb-4 flex gap-1 overflow-x-auto rounded-lg border border-border bg-card p-1"
      >
        {MANAGEMENT_TABS.map((tab) => (
          <button
            key={tab.id}
            type="button"
            role="tab"
            id={`management-tab-${tab.id}`}
            aria-selected={active === tab.id}
            aria-controls={`management-panel-${tab.id}`}
            onClick={() => onChange(tab.id)}
            className={`flex-shrink-0 whitespace-nowrap rounded-md px-3 py-1.5 text-sm font-medium transition-colors ${
              active === tab.id
                ? 'bg-secondary text-foreground'
                : 'text-muted-foreground hover:text-foreground'
            }`}
          >
            {tab.label}
          </button>
        ))}
      </div>
      <section
        id={`management-panel-${active}`}
        role="tabpanel"
        aria-labelledby={`management-tab-${active}`}
      >
        {active === 'cli' && (
          <MyServersCommandLineSection
            serverId={details.server.id}
            capability={details.containerTerminal}
          />
        )}
        {active === 'files' && (
          <MyServersFileManagerSection
            serverId={details.server.id}
            capability={details.fileManager}
            onNotice={onNotice}
          />
        )}
        {active === 'console' && (
          <MyServersGameServerCommandLineSection
            serverId={details.server.id}
            feature={featuresOfKind(details.features, 'console')[0]}
          />
        )}
        {active === 'managed' && (
          <MyServersManagedConfigSection
            details={details}
            onNotice={onNotice}
            onOpenConfig={onOpenConfig}
          />
        )}
      </section>
    </div>
  )
}
