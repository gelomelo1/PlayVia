export type MyServersTab = 'servers' | 'drafts'

interface MyServersTabsProps {
  active: MyServersTab
  onChange: (tab: MyServersTab) => void
  draftCount?: number
}

const TABS: { id: MyServersTab; label: string }[] = [
  { id: 'servers', label: 'Servers' },
  { id: 'drafts', label: 'Drafts' },
]

export function MyServersTabs({
  active,
  onChange,
  draftCount,
}: MyServersTabsProps) {
  return (
    <div
      role="tablist"
      aria-label="My Servers"
      className="mb-5 flex gap-1 border-b border-border"
    >
      {TABS.map((tab) => (
        <button
          key={tab.id}
          type="button"
          role="tab"
          id={`my-servers-tab-${tab.id}`}
          aria-selected={active === tab.id}
          aria-controls={`my-servers-panel-${tab.id}`}
          onClick={() => onChange(tab.id)}
          className={`-mb-px border-b-2 px-4 py-2 text-sm font-medium transition-colors ${
            active === tab.id
              ? 'border-primary text-foreground'
              : 'border-transparent text-muted-foreground hover:text-foreground'
          }`}
        >
          {tab.label}
          {tab.id === 'drafts' &&
            draftCount !== undefined &&
            draftCount > 0 && (
              <span className="ml-2 rounded-full bg-secondary px-1.5 py-0.5 font-mono text-[11px] text-secondary-foreground">
                {draftCount}
              </span>
            )}
        </button>
      ))}
    </div>
  )
}
