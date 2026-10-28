import type { ServerLifecycleStatus } from '../../api/generated/models'

interface StatusBadgeProps {
  status: ServerLifecycleStatus
  size?: 'sm' | 'md'
}

const STATUS_CONFIG: Record<
  ServerLifecycleStatus,
  { dot: string; text: string; label: string; pulse: boolean }
> = {
  creating: {
    dot: 'bg-status-deploying',
    text: 'text-status-deploying',
    label: 'Creating',
    pulse: true,
  },
  starting: {
    dot: 'bg-status-starting',
    text: 'text-status-starting',
    label: 'Starting',
    pulse: true,
  },
  running: {
    dot: 'bg-status-running',
    text: 'text-status-running',
    label: 'Running',
    pulse: false,
  },
  stopping: {
    dot: 'bg-status-stopping',
    text: 'text-status-stopping',
    label: 'Stopping',
    pulse: true,
  },
  stopped: {
    dot: 'bg-status-stopped',
    text: 'text-status-stopped',
    label: 'Stopped',
    pulse: false,
  },
  deleting: {
    dot: 'bg-status-stopping',
    text: 'text-status-stopping',
    label: 'Deleting',
    pulse: true,
  },
  failed: {
    dot: 'bg-status-error',
    text: 'text-status-error',
    label: 'Failed',
    pulse: false,
  },
  restarting: {
    dot: 'bg-status-starting',
    text: 'text-status-starting',
    label: 'Restarting',
    pulse: true,
  },
  updating: {
    dot: 'bg-status-deploying',
    text: 'text-status-deploying',
    label: 'Applying changes',
    pulse: true,
  },
  unknown: {
    dot: 'bg-status-stopped',
    text: 'text-muted-foreground',
    label: 'Unknown',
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
