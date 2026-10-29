import { useCallback, useEffect, useRef, useState } from 'react'
import type {
  RuntimeCapabilityDto,
  ServerSessionServerMessage,
} from '../../api/generated/models'
import { useServerSession } from '../../api/server-sessions'
import { SessionStatusBadge } from './SessionStatusBadge'

interface OutputChunk {
  id: number
  text: string
  tone: 'output' | 'error' | 'system'
}

// Output kept in the browser; the backend keeps its own replay buffer.
const MAX_OUTPUT_CHARACTERS = 200_000

/**
 * The container command line: a shell inside the server's main container,
 * over a persistent WebSocket session. It is a capability of the hosting
 * runtime, independent of the game adapter. The backend picks the container,
 * the shell and a non-root user; nothing here reaches the host.
 */
export function MyServersCommandLineSection({
  serverId,
  capability,
}: {
  serverId: string
  capability: RuntimeCapabilityDto
}) {
  const [chunks, setChunks] = useState<OutputChunk[]>([])
  const [line, setLine] = useState('')
  const [service, setService] = useState<string | null>(null)
  const [history, setHistory] = useState<string[]>([])
  const [historyIndex, setHistoryIndex] = useState<number | null>(null)
  const nextId = useRef(0)
  const output = useRef<HTMLDivElement>(null)
  const available = capability.availability === 'available'

  const append = useCallback((text: string, tone: OutputChunk['tone']) => {
    setChunks((current) => {
      const next = [...current, { id: nextId.current++, text, tone }]
      let size = next.reduce((total, chunk) => total + chunk.text.length, 0)
      while (size > MAX_OUTPUT_CHARACTERS && next.length > 1) {
        size -= next.shift()!.text.length
      }
      return next
    })
  }, [])

  const onMessage = useCallback(
    (message: ServerSessionServerMessage) => {
      switch (message.event) {
        case 'ready':
          setService(message.service ?? null)
          append(
            `Connected to the container of service '${message.service ?? 'unknown'}'.\n`,
            'system',
          )
          break
        case 'output':
          append(
            message.data ?? '',
            message.stream === 'standardError' ? 'error' : 'output',
          )
          break
        case 'error':
          append(`${message.message ?? 'Error'}\n`, 'error')
          break
        case 'exit':
          append(
            `Session ended: ${message.message ?? 'the shell exited'}${
              message.exitCode !== null && message.exitCode !== undefined
                ? ` (exit code ${message.exitCode})`
                : ''
            }\n`,
            'system',
          )
          break
      }
    },
    [append],
  )

  const session = useServerSession({ serverId, kind: 'terminal', onMessage })
  const connected = session.status === 'open'

  useEffect(() => {
    if (output.current) output.current.scrollTop = output.current.scrollHeight
  }, [chunks])

  const submit = () => {
    if (!connected) return
    if (session.send({ action: 'input', data: `${line}\n` })) {
      if (line.trim()) setHistory((items) => [...items.slice(-49), line])
      setHistoryIndex(null)
      setLine('')
    }
  }

  const recall = (direction: -1 | 1) => {
    if (history.length === 0) return
    const index =
      historyIndex === null
        ? direction === -1
          ? history.length - 1
          : null
        : historyIndex + direction
    if (index === null || index < 0) return
    if (index >= history.length) {
      setHistoryIndex(null)
      setLine('')
      return
    }
    setHistoryIndex(index)
    setLine(history[index])
  }

  return (
    <div className="rounded-lg border border-border bg-card p-4">
      <div className="mb-2 flex flex-wrap items-start justify-between gap-2">
        <div>
          <h3 className="font-display text-base font-semibold text-foreground">
            Command Line CLI
          </h3>
          <p className="text-xs text-muted-foreground">
            A shell inside the server&apos;s container
            {service ? ` (service '${service}')` : ''}, running as a non-root
            user. It cannot reach the host machine or other servers.
          </p>
        </div>
        <SessionStatusBadge status={session.status} />
      </div>

      {!available && (
        <div
          className="mb-3 rounded-md border border-border bg-secondary/40 p-3 text-sm text-secondary-foreground"
          role="note"
        >
          <span className="font-medium text-foreground">Unavailable: </span>
          {capability.reason ??
            'The runtime cannot provide a container command line.'}
        </div>
      )}

      <div className="mb-3 flex flex-wrap gap-2">
        {session.status === 'idle' || session.status === 'closed' ? (
          <button
            type="button"
            disabled={!available}
            onClick={session.connect}
            className="rounded-md bg-primary px-4 py-1.5 text-xs font-semibold text-primary-foreground disabled:opacity-50"
          >
            {session.status === 'closed'
              ? 'Open a new session'
              : 'Open terminal'}
          </button>
        ) : (
          <button
            type="button"
            onClick={session.disconnect}
            className="rounded-md border border-border bg-secondary px-3 py-1.5 text-xs font-semibold text-secondary-foreground hover:text-foreground"
          >
            End session
          </button>
        )}
        <button
          type="button"
          onClick={() => setChunks([])}
          className="rounded-md border border-border bg-secondary px-3 py-1.5 text-xs font-medium text-secondary-foreground hover:text-foreground"
        >
          Clear output
        </button>
      </div>

      <div
        ref={output}
        className="h-80 overflow-auto rounded-md border border-border bg-background p-3 font-mono text-xs"
        aria-live="polite"
        aria-label="Terminal output"
      >
        {chunks.length === 0 ? (
          <p className="text-muted-foreground">
            {available
              ? 'Open the terminal to start a shell session.'
              : 'No session.'}
          </p>
        ) : (
          <pre className="whitespace-pre-wrap break-words">
            {chunks.map((chunk) => (
              <span
                key={chunk.id}
                className={
                  chunk.tone === 'error'
                    ? 'text-status-error'
                    : chunk.tone === 'system'
                      ? 'text-accent'
                      : 'text-foreground'
                }
              >
                {chunk.text}
              </span>
            ))}
          </pre>
        )}
      </div>

      <form
        className="mt-3 flex gap-2"
        onSubmit={(event) => {
          event.preventDefault()
          submit()
        }}
      >
        <label htmlFor="container-command" className="sr-only">
          Shell input
        </label>
        <input
          id="container-command"
          value={line}
          disabled={!connected}
          autoComplete="off"
          spellCheck={false}
          onChange={(event) => setLine(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'ArrowUp') {
              event.preventDefault()
              recall(-1)
            } else if (event.key === 'ArrowDown') {
              event.preventDefault()
              recall(1)
            }
          }}
          placeholder={connected ? 'ls -la /data' : 'Not connected'}
          className="min-w-0 flex-1 rounded-md border border-border bg-secondary px-3 py-2 font-mono text-sm text-foreground placeholder:text-muted-foreground focus:border-primary disabled:opacity-50"
        />
        <button
          type="submit"
          disabled={!connected}
          className="rounded-md bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-50"
        >
          Send
        </button>
      </form>
      <p className="mt-2 text-xs text-muted-foreground">
        If the connection drops, PlayVia reconnects to the same shell for up to
        two minutes. Sessions end after 15 minutes without input or after one
        hour.
      </p>
    </div>
  )
}
