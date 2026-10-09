import type { Provider } from '../../assets/mock/mockData'

interface ProviderBadgeProps {
  provider: Provider
  region?: string
  size?: 'sm' | 'md'
}

const PROVIDER_CONFIG: Record<
  Provider,
  { label: string; color: string; bg: string; icon: string }
> = {
  aws: {
    label: 'AWS',
    color: 'text-orange-400',
    bg: 'bg-orange-400/10 border-orange-400/20',
    icon: '☁',
  },
  azure: {
    label: 'Azure',
    color: 'text-sky-400',
    bg: 'bg-sky-400/10 border-sky-400/20',
    icon: '◈',
  },
  local: {
    label: 'Local',
    color: 'text-emerald-400',
    bg: 'bg-emerald-400/10 border-emerald-400/20',
    icon: '⬡',
  },
}

export default function ProviderBadge({
  provider,
  region,
  size = 'md',
}: ProviderBadgeProps) {
  const cfg = PROVIDER_CONFIG[provider]
  const textSize = size === 'sm' ? 'text-xs px-1.5 py-0.5' : 'text-xs px-2 py-1'

  return (
    <span
      className={`inline-flex items-center gap-1 font-mono font-medium rounded border ${cfg.bg} ${cfg.color} ${textSize}`}
    >
      <span className="text-[10px]">{cfg.icon}</span>
      {cfg.label}
      {region && <span className="opacity-70">· {region}</span>}
    </span>
  )
}
