import { useState } from 'react'
import { usePostApiMyServersServerIdConsole } from '../../api/generated/server-management/server-management'
import type { ServerFeatureDto } from '../../api/generated/models'
import { getApiProblem } from '../../utils/api-problem'
import { FeatureNotice } from './FeatureNotice'

interface TranscriptEntry {
  id: number
  command: string
  output: string
  failed: boolean
}

const MAX_COMMAND_LENGTH = 256

/**
 * Game console commands, sent through the server's adapter. The backend
 * validates every command; nothing here reaches a host or container shell.
 */
export function MyServersGameServerCommandLineSection({
  serverId,
  feature,
}: {
  serverId: string
  feature: ServerFeatureDto | undefined
}) {
  const [command, setCommand] = useState('')
  const [transcript, setTranscript] = useState<TranscriptEntry[]>([])
  const run = usePostApiMyServersServerIdConsole()
  const available = feature?.availability === 'available'

  const submit = async () => {
    const text = command.trim()
    if (!text || run.isPending) return
    setCommand('')
    const id = Date.now()
    try {
      const result = await run.mutateAsync({
        serverId,
        data: { command: text },
      })
      setTranscript((current) => [
        ...current.slice(-49),
        {
          id,
          command: result.command,
          output:
            (result.output || '(no output)') +
            (result.truncated ? '\n… output truncated' : ''),
          failed: false,
        },
      ])
    } catch (error) {
      const problem = getApiProblem(error, 'The command could not be run.')
      setTranscript((current) => [
        ...current.slice(-49),
        { id, command: text, output: problem.message, failed: true },
      ])
    }
  }

  return (
    <div className="rounded-lg border border-border bg-card p-4">
      <h3 className="font-display text-base font-semibold text-foreground">
        Game server console
      </h3>
      <p className="mb-3 text-xs text-muted-foreground">
        Runs game commands such as <code className="font-mono">say</code> or{' '}
        <code className="font-mono">time set day</code>. Use Stop and Restart
        for lifecycle changes.
      </p>
      <FeatureNotice feature={feature} />
      <div
        className="mt-3 max-h-72 min-h-32 overflow-auto rounded-md border border-border bg-background p-3 font-mono text-xs"
        aria-live="polite"
        aria-label="Console output"
      >
        {transcript.length === 0 ? (
          <p className="text-muted-foreground">
            No commands run in this session.
          </p>
        ) : (
          transcript.map((entry) => (
            <div key={entry.id} className="mb-2">
              <p className="text-accent">&gt; {entry.command}</p>
              <pre
                className={`whitespace-pre-wrap break-words ${entry.failed ? 'text-status-error' : 'text-foreground'}`}
              >
                {entry.output}
              </pre>
            </div>
          ))
        )}
      </div>
      <form
        className="mt-3 flex gap-2"
        onSubmit={(event) => {
          event.preventDefault()
          void submit()
        }}
      >
        <label htmlFor="game-command" className="sr-only">
          Game command
        </label>
        <input
          id="game-command"
          value={command}
          maxLength={MAX_COMMAND_LENGTH}
          disabled={!available}
          onChange={(event) => setCommand(event.target.value)}
          placeholder={available ? 'say Hello from PlayVia' : 'Unavailable'}
          className="min-w-0 flex-1 rounded-md border border-border bg-secondary px-3 py-2 font-mono text-sm text-foreground placeholder:text-muted-foreground focus:border-primary disabled:opacity-50"
        />
        <button
          type="submit"
          disabled={!available || run.isPending || command.trim() === ''}
          className="rounded-md bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-50"
        >
          {run.isPending ? 'Running…' : 'Run'}
        </button>
      </form>
    </div>
  )
}
