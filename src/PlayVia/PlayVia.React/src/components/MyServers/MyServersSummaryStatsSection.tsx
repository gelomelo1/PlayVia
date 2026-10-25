import type { MyServersSummaryDto } from '../../api/generated/models'

export function MyServersSummaryStatsSection({
  summary,
}: {
  summary: MyServersSummaryDto
}) {
  const cost = summary.estimatedMonthlyCost
  return (
    <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 mb-6">
      {[
        {
          label: 'Total Servers',
          value: summary.totalServers.toString(),
          sub: 'across all hosting modes',
        },
        {
          label: 'Running',
          value: summary.runningServers.toString(),
          sub: `${summary.totalServers - summary.runningServers} not running`,
          accent: true,
        },
        {
          label: 'Total Players',
          value: summary.onlinePlayers.toString(),
          sub: 'online now, where reported',
        },
        {
          label: 'Est. Monthly',
          value: `$${cost.amount.toFixed(2)}`,
          sub: cost.isPlaceholder
            ? 'placeholder — billing not available'
            : 'across all servers',
          title: cost.note,
        },
      ].map((stat) => (
        <div
          key={stat.label}
          className="bg-card border border-border rounded-lg px-4 py-3"
          title={stat.title}
        >
          <p className="text-xs text-muted-foreground uppercase tracking-wider font-medium">
            {stat.label}
          </p>
          <p
            className={`font-display font-bold text-2xl mt-1 ${stat.accent ? 'text-status-running' : 'text-foreground'}`}
          >
            {stat.value}
          </p>
          <p className="text-xs text-muted-foreground mt-0.5">{stat.sub}</p>
        </div>
      ))}
    </div>
  )
}
