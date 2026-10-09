import type { ServerStatus } from '../../assets/mock/mockData'

interface StatusBadgeProps {
  status: ServerStatus
  size?: 'sm' | 'md'
}

const STATUS_CONFIG: Record<
  ServerStatus,
  { dot: string; text: string; label: string; pulse: boolean }
> = {
  running: {
    dot: 'bg-status-running',
    text: 'text-status-running',
    label: 'Running',
    pulse: false,
  },
  stopped: {
    dot: 'bg-status-stopped',
    text: 'text-status-stopped',
    label: 'Stopped',
    pulse: false,
  },
  starting: {
    dot: 'bg-status-starting',
    text: 'text-status-starting',
    label: 'Starting',
    pulse: true,
  },
  stopping: {
    dot: 'bg-status-stopping',
    text: 'text-status-stopping',
    label: 'Stopping',
    pulse: true,
  },
  deploying: {
    dot: 'bg-status-deploying',
    text: 'text-status-deploying',
    label: 'Deploying',
    pulse: true,
  },
  error: {
    dot: 'bg-status-error',
    text: 'text-status-error',
    label: 'Error',
    pulse: false,
  },
}

export default function StatusBadge({ status, size = 'md' }: StatusBadgeProps) {
  const cfg = STATUS_CONFIG[status]
  const dotSize = size === 'sm' ? 'w-1.5 h-1.5' : 'w-2 h-2'
  const textSize = size === 'sm' ? 'text-xs' : 'text-sm'

  return (
    <span
      className={`inline-flex items-center gap-1.5 font-medium ${textSize} ${cfg.text}`}
    >
      <span
        className={`${dotSize} rounded-full ${cfg.dot} ${cfg.pulse ? 'animate-pulse' : ''} flex-shrink-0`}
      />
      {cfg.label}
    </span>
  )
}
