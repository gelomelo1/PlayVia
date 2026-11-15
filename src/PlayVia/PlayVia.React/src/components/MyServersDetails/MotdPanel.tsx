import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import {
  useGetApiMyServersServerIdMotd,
  usePutApiMyServersServerIdMotd,
} from '../../api/generated/server-management/server-management'
import type {
  ServerDetailsDto,
  ServerRestartOptions,
} from '../../api/generated/models'
import { useRestartChoice } from '../../hooks/use-restart-choice'
import type { DetailsNotice } from '../../types/server-details'
import { createIdempotencyKey } from '../../utils/api-problem'
import { describeProblem } from '../../utils/server-content'
import { invalidateServerQueries } from '../../utils/server-queries'
import { ShutdownDialog } from './ShutdownDialog'

/**
 * The message of the day: the configured value (from the server's
 * configuration file), what the running server shows, and a change that the
 * backend applies with a tracked operation. When the game reads the MOTD at
 * startup only, a running server is restarted with the owner's restart
 * choice; the change counts as applied only when that operation completes.
 * The game's rules (length, lines, formatting) come from the backend, which
 * validates every change through the game's adapter.
 */
export function MotdPanel({
  details,
  onNotice,
}: {
  details: ServerDetailsDto
  onNotice: (notice: DetailsNotice) => void
}) {
  const serverId = details.server.id
  const queryClient = useQueryClient()
  const motd = useGetApiMyServersServerIdMotd(serverId, {
    query: { retry: false, staleTime: 0 },
  })
  const update = usePutApiMyServersServerIdMotd()
  const restart = useRestartChoice()
  const [draft, setDraft] = useState<string | null>(null)
  const data = motd.data
  const value = draft ?? data?.configured ?? ''
  const running = details.server.runtimeState === 'running'
  // A running server is restarted only when the game reads the MOTD at startup.
  const restarts = running && (data?.appliesAfterRestart ?? true)
  const busy = update.isPending || details.server.currentOperation !== null
  const lines = value.split('\n')
  const maxLines = data?.maxLines ?? 1
  const problem =
    value.trim().length === 0
      ? 'Enter a message of the day.'
      : data && value.length > data.maxLength
        ? `At most ${data.maxLength} characters.`
        : lines.length > maxLines
          ? maxLines === 1
            ? 'One line only.'
            : `At most ${maxLines} lines.`
          : null

  const apply = (restartOptions: ServerRestartOptions | undefined) =>
    void (async () => {
      try {
        await update.mutateAsync({
          serverId,
          data: {
            motd: value,
            restart: restartOptions,
            idempotencyKey: createIdempotencyKey(),
          },
        })
        setDraft(null)
        onNotice({
          tone: 'success',
          message: restarts
            ? 'The MOTD change was accepted. Its progress is shown above; it counts as applied when the restart completes.'
            : running
              ? 'The MOTD change was accepted. Its progress is shown above.'
              : 'The MOTD change was accepted. The stopped server shows it after its next start.',
        })
      } catch (error) {
        onNotice({
          tone: 'error',
          message: describeProblem(error, 'The MOTD could not be changed.'),
        })
      } finally {
        await invalidateServerQueries(queryClient, serverId)
      }
    })()

  if (motd.isPending) {
    return (
      <div
        className="h-24 animate-pulse rounded bg-secondary"
        role="status"
        aria-label="Loading MOTD"
      />
    )
  }

  if (!data) {
    return (
      <p className="text-sm text-status-error">
        {describeProblem(motd.error, 'The MOTD could not be loaded.')}
      </p>
    )
  }

  return (
    <div className="space-y-3">
      <p className="rounded-md border border-status-starting/30 bg-status-starting/5 p-2 text-xs text-secondary-foreground">
        {data.appliesAfterRestart ? 'Requires a restart: ' : ''}
        {data.applyBehavior}
      </p>
      <dl className="grid grid-cols-1 gap-2 text-sm sm:grid-cols-2">
        <div>
          <dt className="text-xs text-muted-foreground">Configured</dt>
          <dd className="whitespace-pre-wrap font-mono text-foreground">
            {data.readError ??
              data.configured ??
              'Not set yet (the image writes a default on the first start).'}
          </dd>
        </div>
        <div>
          <dt className="text-xs text-muted-foreground">
            Shown in the server list now
          </dt>
          <dd className="whitespace-pre-wrap font-mono text-foreground">
            {data.live ??
              (running ? 'Not reported' : 'The server is not running.')}
          </dd>
        </div>
      </dl>
      {data.restartPending && (
        <p className="text-xs text-status-starting" role="status">
          The running server still shows another MOTD; it changes after the next
          restart.
        </p>
      )}
      <label className="block">
        <span className="mb-1 block text-sm font-medium text-foreground">
          New message of the day
        </span>
        <textarea
          value={value}
          rows={Math.min(maxLines, 4)}
          maxLength={data.maxLength}
          onChange={(event) => setDraft(event.target.value)}
          className="w-full rounded-md border border-border bg-secondary px-3 py-2 font-mono text-sm text-foreground"
        />
        <span className="mt-1 block text-xs text-muted-foreground">
          Up to {maxLines === 1 ? 'one line' : `${maxLines} lines`} and{' '}
          {data.maxLength} characters.
          {data.inputHelp ? ` ${data.inputHelp}` : ''}
        </span>
      </label>
      {draft !== null && problem && (
        <p className="text-xs text-status-error">{problem}</p>
      )}
      <button
        type="button"
        disabled={
          busy ||
          draft === null ||
          problem !== null ||
          value === data.configured
        }
        onClick={() =>
          restart.request(
            restarts,
            'The server is running and reads the MOTD only when it starts, so it is restarted to apply the new MOTD. Choose how.',
            apply,
          )
        }
        className="rounded-md bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-50"
      >
        {restarts ? 'Change and restart…' : 'Change MOTD'}
      </button>
      <ShutdownDialog
        kind={restart.pending ? 'restart' : null}
        serverName={details.server.name}
        actions={details.actions}
        purpose={restart.pending?.purpose}
        busy={busy}
        onConfirm={restart.confirm}
        onClose={restart.close}
      />
    </div>
  )
}
