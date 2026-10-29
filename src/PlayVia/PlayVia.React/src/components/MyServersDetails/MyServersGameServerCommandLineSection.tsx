import { useCallback, useEffect, useRef, useState } from 'react'
import type {
  ServerFeatureDto,
  ServerSessionServerMessage,
} from '../../api/generated/models'
import { useServerSession } from '../../api/server-sessions'
import { FeatureUnavailableExplanation } from './FeatureAccordion'
import { SessionStatusBadge } from './SessionStatusBadge'

interface ConsoleEntry {
  id: number
  kind: 'command' | 'result' | 'log' | 'error' | 'system'
  text: string
}

const MAX_COMMAND_LENGTH = 256
const MAX_ENTRIES = 1000

/**
 * The game server console: game commands sent through the adapter (never a
 * shell) over a persistent WebSocket session, with their responses and, when
 * the server log is a verified feature, live log lines. It is enabled only
 * when the backend reports the console feature as available, which requires
 * the registry entry, the adapter's implementation, the version's verified
 * declaration and a hosting mode with runtime access.
 */
export function MyServersGameServerCommandLineSection({
  serverId,
  feature,
}: {
  serverId: string
  feature: ServerFeatureDto | undefined
}) {
  const [entries, setEntries] = useState<ConsoleEntry[]>([])
  const [command, setCommand] = useState('')
  const [pending, setPending] = useState<number[]>([])
  const nextId = useRef(1)
  const output = useRef<HTMLDivElement>(null)
  const available = feature?.availability === 'available'

  const append = useCallback((kind: ConsoleEntry['kind'], text: string) => {
    setEntries((current) => [
      ...current.slice(-(MAX_ENTRIES - 1)),
      { id: nextId.current++, kind, text },
    ])
  }, [])

  const onMessage = useCallback(
    (message: ServerSessionServerMessage) => {
      switch (message.event) {
        case 'ready':
          append(
            'system',
            message.logStreaming
              ? 'Connected. The server log is streamed live.'
              : `Connected. ${message.message ?? 'The server log is not streamed.'}`,
          )
          break
        case 'log':
          append('log', message.data ?? '')
          break
        case 'result':
          setPending((ids) => ids.filter((id) => id !== message.commandId))
          append(
            'result',
            (message.data || '(no output)') +
              (message.truncated ? '\n… output truncated' : ''),
          )
          break
        case 'error':
          setPending((ids) => ids.filter((id) => id !== message.commandId))
          append('error', message.message ?? 'The command failed.')
          break
        case 'exit':
          setPending([])
          append('system', `Session ended: ${message.message ?? ''}`)
          break
      }
    },
    [append],
  )

  const session = useServerSession({ serverId, kind: 'console', onMessage })
  const { connect, disconnect } = session
  const connected = session.status === 'open'

  // The console connects while the feature is usable and disconnects otherwise.
  useEffect(() => {
    if (available) connect()
    else disconnect()
  }, [available, connect, disconnect])

  useEffect(() => {
    if (output.current) output.current.scrollTop = output.current.scrollHeight
  }, [entries])

  const submit = () => {
    const text = command.trim()
    if (!text || !connected) return
    const id = nextId.current++
    if (session.send({ action: 'command', command: text, commandId: id })) {
      setPending((ids) => [...ids, id])
      append('command', text)
      setCommand('')
    }
  }

  return (
    <div className="rounded-lg border border-border bg-card p-4">
      <div className="mb-2 flex flex-wrap items-start justify-between gap-2">
        <div>
          <h3 className="font-display text-base font-semibold text-foreground">
            Game Server Console
          </h3>
          <p className="text-xs text-muted-foreground">
            Runs game commands such as <code className="font-mono">say</code> or{' '}
            <code className="font-mono">time set day</code>. Use Stop and
            Restart for lifecycle changes.
          </p>
        </div>
        <SessionStatusBadge status={session.status} />
      </div>

      {!available && (
        <div className="mb-3 rounded-md border border-border bg-secondary/40 p-3">
          {feature ? (
            <FeatureUnavailableExplanation feature={feature} />
          ) : (
            <p className="text-sm text-secondary-foreground">
              The adapter registry has no game console for this server.
            </p>
          )}
        </div>
      )}

      {available && session.status === 'closed' && (
        <button
          type="button"
          onClick={connect}
          className="mb-3 rounded-md bg-primary px-4 py-1.5 text-xs font-semibold text-primary-foreground"
        >
          Reconnect
        </button>
      )}

      <div
        ref={output}
        className="h-80 overflow-auto rounded-md border border-border bg-background p-3 font-mono text-xs"
        aria-live="polite"
        aria-label="Console output"
      >
        {entries.length === 0 ? (
          <p className="text-muted-foreground">
            {available ? 'Connecting to the console…' : 'No session.'}
          </p>
        ) : (
          entries.map((entry) => (
            <pre
              key={entry.id}
              className={`whitespace-pre-wrap break-words ${
                entry.kind === 'command'
                  ? 'text-accent'
                  : entry.kind === 'error'
                    ? 'text-status-error'
                    : entry.kind === 'log'
                      ? 'text-muted-foreground'
                      : entry.kind === 'system'
                        ? 'italic text-secondary-foreground'
                        : 'text-foreground'
              }`}
            >
              {entry.kind === 'command' ? `> ${entry.text}` : entry.text}
            </pre>
          ))
        )}
      </div>

      <form
        className="mt-3 flex gap-2"
        onSubmit={(event) => {
          event.preventDefault()
          submit()
        }}
      >
        <label htmlFor="game-command" className="sr-only">
          Game command
        </label>
        <input
          id="game-command"
          value={command}
          maxLength={MAX_COMMAND_LENGTH}
          disabled={!connected}
          autoComplete="off"
          onChange={(event) => setCommand(event.target.value)}
          placeholder={connected ? 'say Hello from PlayVia' : 'Unavailable'}
          className="min-w-0 flex-1 rounded-md border border-border bg-secondary px-3 py-2 font-mono text-sm text-foreground placeholder:text-muted-foreground focus:border-primary disabled:opacity-50"
        />
        <button
          type="submit"
          disabled={!connected || command.trim() === ''}
          className="rounded-md bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-50"
        >
          {pending.length > 0 ? 'Running…' : 'Run'}
        </button>
      </form>
    </div>
  )
}
