import {
  DETAILS_TABS,
  type DetailsTab,
} from '../../constants/server-details-tabs'

interface MyServersDetailsTabsProps {
  active: DetailsTab
  onChange: (tab: DetailsTab) => void
}

/** The same six tabs, in the same order, for every server. */
export function MyServersDetailsTabs({
  active,
  onChange,
}: MyServersDetailsTabsProps) {
  return (
    <div
      role="tablist"
      aria-label="Server details"
      className="mb-5 flex gap-1 overflow-x-auto border-b border-border"
    >
      {DETAILS_TABS.map((tab) => (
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
        </button>
      ))}
    </div>
  )
}
