import type { ReactNode } from 'react'

interface InlineAlertProps {
  tone?: 'error' | 'info' | 'success'
  title?: string
  children?: ReactNode
  action?: ReactNode
}

const TONES = {
  error: 'border-status-error/30 bg-status-error/10 text-status-error',
  info: 'border-primary/30 bg-primary/10 text-foreground',
  success: 'border-status-running/30 bg-status-running/10 text-foreground',
}

/** Non-disruptive message box for inline errors and notices. */
export function InlineAlert({
  tone = 'info',
  title,
  children,
  action,
}: InlineAlertProps) {
  return (
    <div
      className={`flex flex-col gap-3 rounded-lg border p-4 text-sm sm:flex-row sm:items-start sm:justify-between ${TONES[tone]}`}
      role={tone === 'error' ? 'alert' : 'status'}
    >
      <div className="min-w-0">
        {title && <p className="font-semibold">{title}</p>}
        {children && (
          <div className={title ? 'mt-1 text-sm opacity-90' : ''}>
            {children}
          </div>
        )}
      </div>
      {action && <div className="flex-shrink-0">{action}</div>}
    </div>
  )
}
