import type { ServerSessionStatus } from '../../api/server-sessions'

const LABELS: Record<ServerSessionStatus, string> = {
  idle: 'Not connected',
  connecting: 'Connecting…',
  open: 'Connected',
  reconnecting: 'Connection lost, reconnecting…',
  closed: 'Disconnected',
}

const STYLES: Record<ServerSessionStatus, string> = {
  idle: 'text-muted-foreground border-border bg-secondary',
  connecting:
    'text-status-starting border-status-starting/30 bg-status-starting/10',
  open: 'text-status-running border-status-running/30 bg-status-running/10',
  reconnecting:
    'text-status-starting border-status-starting/30 bg-status-starting/10',
  closed: 'text-muted-foreground border-border bg-secondary',
}

export function SessionStatusBadge({
  status,
}: {
  status: ServerSessionStatus
}) {
  return (
    <span
      className={`inline-flex rounded border px-1.5 py-0.5 text-[11px] font-medium ${STYLES[status]}`}
      role="status"
    >
      {LABELS[status]}
    </span>
  )
}
