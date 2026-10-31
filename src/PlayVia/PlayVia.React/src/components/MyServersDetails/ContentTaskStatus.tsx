import { useEffect, useRef } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import {
  cancelContentTask,
  dismissContentTask,
  type ContentKind,
} from '../../contexts/content-tasks-store'
import { useContentTask } from '../../hooks/use-content-task'
import { formatBytes } from '../../utils/format'
import { invalidateServerQueries } from '../../utils/server-queries'
import { ServerOperationProgress } from '../MyServers/ServerOperationProgress'

const KIND_LABEL: Record<ContentKind, string> = {
  mods: 'A mod request',
  worlds: 'A world request',
}

function Spinner() {
  return (
    <span
      className="inline-block h-3.5 w-3.5 flex-shrink-0 animate-spin rounded-full border-2 border-primary border-t-transparent"
      aria-hidden="true"
    />
  )
}

function SmallButton({
  onClick,
  children,
}: {
  onClick: () => void
  children: string
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      className="rounded-md border border-border bg-secondary px-3 py-1 text-xs font-semibold text-secondary-foreground hover:text-foreground"
    >
      {children}
    </button>
  )
}

/**
 * Feedback for the server's current mod or world request, from the click
 * until the operation it started has finished: the upload's real byte
 * progress, the API's archive checks (which have no measurable progress, so
 * none is invented), then the operation's own persisted stages, and finally
 * its outcome.
 */
export function ContentTaskStatus({
  serverId,
  kind,
}: {
  serverId: string
  kind: ContentKind
}) {
  const queryClient = useQueryClient()
  const { task, operation, finished, lost, active } = useContentTask(serverId)

  // Whatever the operation changed (the lists, the server's state) is
  // reloaded as soon as it ends.
  const reloaded = useRef<string | null>(null)
  const operationId = operation?.operationId ?? null
  useEffect(() => {
    if (finished && operationId && reloaded.current !== operationId) {
      reloaded.current = operationId
      void invalidateServerQueries(queryClient, serverId)
    }
  }, [finished, operationId, queryClient, serverId])

  if (!task) return null
  if (task.kind !== kind) {
    return active ? (
      <p
        className="flex items-center gap-2 text-xs text-muted-foreground"
        role="status"
      >
        <Spinner />
        {KIND_LABEL[task.kind]} of this server is in progress: {task.title}.
      </p>
    ) : null
  }

  const dismiss = (
    <SmallButton onClick={() => dismissContentTask(serverId)}>
      Dismiss
    </SmallButton>
  )

  if (task.phase === 'sending' || task.phase === 'processing') {
    const percent =
      task.totalBytes && task.totalBytes > 0
        ? Math.min(100, Math.round((task.sentBytes / task.totalBytes) * 100))
        : null
    return (
      <div
        className="space-y-2 rounded-md border border-primary/20 bg-primary/5 px-3 py-2.5"
        role="status"
        aria-live="polite"
      >
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="flex items-center gap-2 text-sm text-foreground">
            <Spinner />
            {task.phase === 'processing'
              ? `${task.title}: the server is inspecting, extracting and validating the archive…`
              : task.fileName
                ? `${task.title}: uploading${percent !== null ? ` ${percent}%` : '…'}`
                : `${task.title}: sending the request…`}
          </p>
          <SmallButton onClick={() => cancelContentTask(serverId)}>
            Cancel
          </SmallButton>
        </div>
        {task.fileName && task.phase === 'sending' && percent !== null && (
          <>
            <div
              className="h-1 overflow-hidden rounded-full bg-secondary"
              role="progressbar"
              aria-valuemin={0}
              aria-valuemax={100}
              aria-valuenow={percent}
              aria-label={`Uploading ${task.fileName}`}
            >
              <div
                className="h-full rounded-full bg-primary transition-all"
                style={{ width: `${percent}%` }}
              />
            </div>
            <p className="text-xs text-muted-foreground">
              {formatBytes(task.sentBytes)} of{' '}
              {formatBytes(task.totalBytes ?? 0)} sent
            </p>
          </>
        )}
      </div>
    )
  }

  if (task.phase === 'rejected' || task.phase === 'cancelled') {
    return (
      <div
        className={`flex flex-wrap items-start justify-between gap-2 rounded-md border px-3 py-2.5 text-sm ${
          task.phase === 'rejected'
            ? 'border-status-error/30 bg-status-error/5 text-status-error'
            : 'border-border bg-secondary/40 text-secondary-foreground'
        }`}
        role={task.phase === 'rejected' ? 'alert' : 'status'}
      >
        <p className="min-w-0 flex-1">
          {task.phase === 'rejected'
            ? `${task.title} failed: ${task.error}`
            : `${task.title} was cancelled before the server confirmed it. If it had already been accepted, its progress appears in the server status above.`}
        </p>
        {dismiss}
      </div>
    )
  }

  // Accepted: the operation's persisted progress.
  if (lost) {
    return (
      <div
        className="flex flex-wrap items-start justify-between gap-2 rounded-md border border-border bg-secondary/40 px-3 py-2.5 text-sm text-secondary-foreground"
        role="status"
      >
        <p className="min-w-0 flex-1">
          {task.title} was accepted, but its progress could not be read. The
          server status above shows its outcome.
        </p>
        {dismiss}
      </div>
    )
  }

  if (!operation) {
    return (
      <p
        className="flex items-center gap-2 text-sm text-foreground"
        role="status"
      >
        <Spinner />
        {task.title}: accepted, waiting for the server…
      </p>
    )
  }

  if (operation.status === 'succeeded') {
    const notes = [...task.notes, ...(operation.notes ?? [])]
    return (
      <div
        className="flex flex-wrap items-start justify-between gap-2 rounded-md border border-status-running/30 bg-status-running/5 px-3 py-2.5 text-sm text-foreground"
        role="status"
      >
        <div className="min-w-0 flex-1">
          <p>{task.successMessage}</p>
          {notes.length > 0 && (
            <ul className="mt-1 list-disc space-y-0.5 pl-5 text-xs text-status-starting">
              {notes.map((note) => (
                <li key={note}>{note}</li>
              ))}
            </ul>
          )}
        </div>
        {dismiss}
      </div>
    )
  }

  return (
    <div className="space-y-2" role={finished ? 'alert' : 'status'}>
      <p className="flex items-center gap-2 text-xs font-medium text-muted-foreground">
        {!finished && <Spinner />}
        {task.title}
      </p>
      <ServerOperationProgress operation={operation} expanded={finished} />
      {finished && <div className="flex justify-end">{dismiss}</div>}
    </div>
  )
}
