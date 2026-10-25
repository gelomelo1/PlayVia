import type { HostingMode } from '../../api/generated/models'
import { HOSTING_MODE_LABELS } from '../../constants/hosting-modes'

interface HostingModeBadgeProps {
  hostingMode: HostingMode
  size?: 'sm' | 'md'
}

const HOSTING_MODE_CONFIG: Record<
  HostingMode,
  { color: string; bg: string; icon: string }
> = {
  local: {
    color: 'text-emerald-400',
    bg: 'bg-emerald-400/10 border-emerald-400/20',
    icon: '⬡',
  },
  byoc: {
    color: 'text-orange-400',
    bg: 'bg-orange-400/10 border-orange-400/20',
    icon: '☁',
  },
  playViaHosted: {
    color: 'text-sky-400',
    bg: 'bg-sky-400/10 border-sky-400/20',
    icon: '◈',
  },
  test: {
    color: 'text-violet-300',
    bg: 'bg-violet-400/10 border-violet-400/20',
    icon: '⚙',
  },
}

export default function HostingModeBadge({
  hostingMode,
  size = 'md',
}: HostingModeBadgeProps) {
  const cfg = HOSTING_MODE_CONFIG[hostingMode]
  const textSize = size === 'sm' ? 'text-xs px-1.5 py-0.5' : 'text-xs px-2 py-1'

  return (
    <span
      className={`inline-flex items-center gap-1 font-mono font-medium rounded border ${cfg.bg} ${cfg.color} ${textSize}`}
    >
      <span className="text-[10px]">{cfg.icon}</span>
      {HOSTING_MODE_LABELS[hostingMode]}
    </span>
  )
}
