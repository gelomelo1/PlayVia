import type { ServerFeatureDto } from '../../api/generated/models'
import { findFeature } from './features'

import { TABS, type DetailsTab } from './details-tabs'

interface MyServersDetailsTabsProps {
  active: DetailsTab
  features: ServerFeatureDto[]
  onChange: (tab: DetailsTab) => void
}

/** Tabs stay reachable even when a feature is unsupported, to explain why. */
export function MyServersDetailsTabs({
  active,
  features,
  onChange,
}: MyServersDetailsTabsProps) {
  return (
    <div
      role="tablist"
      aria-label="Server details"
      className="mb-5 flex gap-1 overflow-x-auto border-b border-border"
    >
      {TABS.map((tab) => {
        const feature = tab.feature
          ? findFeature(features, tab.feature)
          : undefined
        const supported =
          !tab.feature ||
          feature?.availability === 'available' ||
          feature?.availability === 'unavailable'
        return (
          <button
            key={tab.id}
            type="button"
            role="tab"
            id={`server-tab-${tab.id}`}
            aria-selected={active === tab.id}
            aria-controls={`server-panel-${tab.id}`}
            onClick={() => onChange(tab.id)}
            className={`-mb-px flex-shrink-0 whitespace-nowrap border-b-2 px-4 py-2.5 text-sm font-medium transition-colors ${
              active === tab.id
                ? 'border-primary text-foreground'
                : 'border-transparent text-muted-foreground hover:text-foreground'
            }`}
          >
            {tab.label}
            {!supported && (
              <span className="ml-1.5 text-[11px] text-muted-foreground">
                (not supported)
              </span>
            )}
          </button>
        )
      })}
    </div>
  )
}
