import type {
  ServerOperationProgressDto,
  ServerOperationStepState,
} from '../../api/generated/models'
import { useNow } from '../../hooks/use-now'
import { formatDuration } from '../../utils/format'

const STEP_STYLES: Record<
  ServerOperationStepState,
  { marker: string; text: string; symbol: string }
> = {
  completed: {
    marker: 'border-primary bg-primary text-primary-foreground',
    text: 'text-foreground/80',
    symbol: '✓',
  },
  active: {
    marker: 'border-primary bg-primary/15 text-primary animate-pulse',
    text: 'text-foreground font-medium',
    symbol: '•',
  },
  failed: {
    marker: 'border-status-error bg-status-error/15 text-status-error',
    text: 'text-status-error font-medium',
    symbol: '!',
  },
  pending: {
    marker: 'border-border bg-secondary text-muted-foreground',
    text: 'text-muted-foreground',
    symbol: '',
  },
}

interface ServerOperationProgressProps {
  operation: ServerOperationProgressDto
  expanded: boolean
}

/** Persisted backend progress of one lifecycle operation. */
export function ServerOperationProgress({
  operation,
  expanded,
}: ServerOperationProgressProps) {
  const failed =
    operation.status === 'failed' || operation.status === 'cancelled'
  const completed = operation.steps.filter(
    (step) => step.state === 'completed',
  ).length
  // A warned stop or restart runs at a time the backend scheduled.
  const scheduled = operation.scheduledFor
    ? new Date(operation.scheduledFor)
    : null
  const now = useNow(scheduled !== null)
  const notes = operation.notes ?? []
  // The end of the server log when the game stopped by itself while starting.
  const log = operation.issues.filter((issue) => issue.code === 'server_log')
  const problems = operation.issues.filter(
    (issue) => issue.code !== 'server_log',
  )

  return (
    <div
      className={`rounded-md border px-3 py-2.5 ${
        failed
          ? 'border-status-error/30 bg-status-error/5'
          : 'border-primary/20 bg-primary/5'
      }`}
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p
          className={`text-sm ${failed ? 'text-status-error' : 'text-foreground'}`}
        >
          {failed
            ? operation.errorMessage || operation.message
            : operation.message}
        </p>
        {!failed && operation.steps.length > 0 && (
          <span className="font-mono text-xs text-muted-foreground">
            Step {Math.min(completed + 1, operation.steps.length)} of{' '}
            {operation.steps.length}
          </span>
        )}
      </div>

      {scheduled && (
        <p className="mt-1 text-xs text-status-starting" role="timer">
          Scheduled for{' '}
          {scheduled.toLocaleTimeString(undefined, { timeStyle: 'short' })} (
          {formatDuration((scheduled.getTime() - now) / 1000)} left). Players
          are being warned; you can cancel until then.
        </p>
      )}

      {notes.length > 0 && (
        <ul className="mt-1 list-disc space-y-0.5 pl-5 text-xs text-status-starting">
          {notes.map((note) => (
            <li key={note}>{note}</li>
          ))}
        </ul>
      )}

      {!failed && operation.steps.length > 0 && (
        <div
          className="mt-2 h-1 overflow-hidden rounded-full bg-secondary"
          role="progressbar"
          aria-valuemin={0}
          aria-valuemax={operation.steps.length}
          aria-valuenow={completed}
          aria-label="Operation progress"
        >
          <div
            className="h-full rounded-full bg-primary transition-all"
            style={{
              width: `${Math.round((completed / operation.steps.length) * 100)}%`,
            }}
          />
        </div>
      )}

      {expanded && (
        <>
          <ol className="mt-3 space-y-1.5">
            {operation.steps.map((step) => {
              const style = STEP_STYLES[step.state]
              return (
                <li key={step.code} className="flex items-center gap-2 text-xs">
                  <span
                    className={`flex h-4 w-4 flex-shrink-0 items-center justify-center rounded-full border text-[10px] font-bold ${style.marker}`}
                    aria-hidden="true"
                  >
                    {style.symbol}
                  </span>
                  <span className={style.text}>{step.label}</span>
                  <span className="sr-only">({step.state})</span>
                </li>
              )
            })}
          </ol>
          {problems.length > 0 && (
            <ul className="mt-3 list-disc space-y-1 pl-5 text-xs text-status-error">
              {problems.map((issue, index) => (
                <li key={`${issue.code}-${index}`}>{issue.message}</li>
              ))}
            </ul>
          )}
          {log.length > 0 && (
            <pre
              className="mt-3 max-h-64 overflow-auto whitespace-pre-wrap break-words rounded-md border border-border bg-[#0b0f14] p-2 font-mono text-[11px] leading-relaxed text-[#e6edf3]"
              aria-label="The last lines of the server log"
            >
              {log.map((issue) => issue.message).join('\n')}
            </pre>
          )}
          {failed && operation.errorCode && (
            <p className="mt-2 font-mono text-[11px] text-muted-foreground">
              Error code: {operation.errorCode}
            </p>
          )}
        </>
      )}
    </div>
  )
}
