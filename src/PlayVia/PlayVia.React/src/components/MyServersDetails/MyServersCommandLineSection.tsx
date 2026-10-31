import { useCallback, useEffect, useRef, useState } from 'react'
import { FitAddon } from '@xterm/addon-fit'
import { Terminal } from '@xterm/xterm'
import '@xterm/xterm/css/xterm.css'
import type {
  RuntimeCapabilityDto,
  ServerSessionServerMessage,
} from '../../api/generated/models'
import { useServerSession, type TerminalSize } from '../../api/server-sessions'
import { SessionStatusBadge } from './SessionStatusBadge'

// Keystrokes typed within this window are sent as one message.
const INPUT_FLUSH_MS = 8
// The backend accepts at most 4096 characters per input message.
const MAX_INPUT_CHARACTERS = 4000

const THEME = {
  background: '#0b0f14',
  foreground: '#e6edf3',
  cursor: '#e6edf3',
  selectionBackground: '#264f78',
}

/** Writes a PlayVia notice into the terminal, visually apart from shell output. */
function notice(text: string, color: 'dim' | 'red' | 'yellow' = 'dim') {
  const code = color === 'red' ? '31' : color === 'yellow' ? '33' : '2'
  return `\r\n\x1b[${code}m[PlayVia] ${text}\x1b[0m\r\n`
}

/**
 * The container command line: a real terminal emulator (xterm.js) attached
 * to a shell on a pseudo-terminal inside the server's main container, over a
 * persistent WebSocket session. Keystrokes, control keys and window size go
 * to the container as they happen, and the raw terminal output (cursor
 * movement, colors, full-screen programs such as nano) is rendered here.
 * It is a capability of the hosting runtime, independent of the game adapter.
 * The backend picks the container, the shell and a non-root user; nothing
 * here reaches the host.
 */
export function MyServersCommandLineSection({
  serverId,
  capability,
}: {
  serverId: string
  capability: RuntimeCapabilityDto
}) {
  const container = useRef<HTMLDivElement>(null)
  const terminal = useRef<Terminal | null>(null)
  const fit = useRef<FitAddon | null>(null)
  const pendingInput = useRef('')
  const flushTimer = useRef<number | undefined>(undefined)
  const [service, setService] = useState<string | null>(null)
  const [ended, setEnded] = useState<string | null>(null)
  const available = capability.availability === 'available'

  const getSize = useCallback((): TerminalSize | null => {
    const current = terminal.current
    return current ? { columns: current.cols, rows: current.rows } : null
  }, [])

  const onMessage = useCallback((message: ServerSessionServerMessage) => {
    const term = terminal.current
    switch (message.event) {
      case 'ready':
        // A reconnect replays the session's recent output from the backend.
        term?.reset()
        setService(message.service ?? null)
        setEnded(null)
        term?.focus()
        break
      case 'output':
        term?.write(message.data ?? '')
        break
      case 'error':
        term?.write(notice(message.message ?? 'Error', 'red'))
        break
      case 'exit': {
        const text = `${message.message ?? 'The session ended.'}${
          message.exitCode !== null && message.exitCode !== undefined
            ? ` (exit code ${message.exitCode})`
            : ''
        }`
        setEnded(text)
        term?.write(notice(`Session ended: ${text}`, 'yellow'))
        break
      }
    }
  }, [])

  const session = useServerSession({
    serverId,
    kind: 'terminal',
    onMessage,
    getSize,
  })
  const send = session.send
  const connected = session.status === 'open'

  // One terminal per mounted section; it survives reconnects.
  useEffect(() => {
    const element = container.current
    if (!element) return
    const term = new Terminal({
      cursorBlink: true,
      fontFamily:
        'ui-monospace, SFMono-Regular, Menlo, Consolas, "Liberation Mono", monospace',
      fontSize: 13,
      scrollback: 5000,
      theme: THEME,
    })
    const fitAddon = new FitAddon()
    term.loadAddon(fitAddon)
    term.open(element)
    fitAddon.fit()
    terminal.current = term
    fit.current = fitAddon
    term.write(
      '\x1b[2mOpen the terminal to start a shell in the server container.\x1b[0m\r\n',
    )

    const resize = new ResizeObserver(() => fitAddon.fit())
    resize.observe(element)
    return () => {
      resize.disconnect()
      window.clearTimeout(flushTimer.current)
      term.dispose()
      terminal.current = null
      fit.current = null
    }
  }, [])

  // Keystrokes and pastes are batched briefly and sent in bounded messages.
  useEffect(() => {
    const term = terminal.current
    if (!term) return
    const flush = () => {
      flushTimer.current = undefined
      while (pendingInput.current.length > 0) {
        const chunk = pendingInput.current.slice(0, MAX_INPUT_CHARACTERS)
        pendingInput.current = pendingInput.current.slice(chunk.length)
        if (!send({ action: 'input', data: chunk })) {
          pendingInput.current = ''
        }
      }
    }
    const data = term.onData((input) => {
      if (!connected) return
      pendingInput.current += input
      flushTimer.current ??= window.setTimeout(flush, INPUT_FLUSH_MS)
    })
    const size = term.onResize(({ cols, rows }) => {
      if (connected) send({ action: 'resize', columns: cols, rows })
    })
    return () => {
      data.dispose()
      size.dispose()
    }
  }, [connected, send])

  // The window size may have changed while disconnected.
  useEffect(() => {
    const term = terminal.current
    if (connected && term) {
      fit.current?.fit()
      send({ action: 'resize', columns: term.cols, rows: term.rows })
    }
  }, [connected, send])

  const connect = () => {
    setEnded(null)
    terminal.current?.reset()
    terminal.current?.write('\x1b[2mConnecting…\x1b[0m\r\n')
    session.connect()
  }

  return (
    <div className="rounded-lg border border-border bg-card p-4">
      <div className="mb-2 flex flex-wrap items-start justify-between gap-2">
        <div>
          <h3 className="font-display text-base font-semibold text-foreground">
            Command Line CLI
          </h3>
          <p className="text-xs text-muted-foreground">
            An interactive terminal inside the server&apos;s container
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

      <div className="mb-3 flex flex-wrap items-center gap-2">
        {session.status === 'idle' || session.status === 'closed' ? (
          <button
            type="button"
            disabled={!available}
            onClick={connect}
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
          onClick={() => terminal.current?.clear()}
          className="rounded-md border border-border bg-secondary px-3 py-1.5 text-xs font-medium text-secondary-foreground hover:text-foreground"
        >
          Clear scrollback
        </button>
        {session.status === 'reconnecting' && (
          <span className="text-xs text-status-starting" role="status">
            Connection lost — reconnecting to the same shell…
          </span>
        )}
      </div>

      {ended && (
        <p className="mb-2 text-xs text-status-starting" role="status">
          Session ended: {ended}
        </p>
      )}

      <div
        ref={container}
        className="h-[28rem] overflow-hidden rounded-md border border-border bg-[#0b0f14] p-2"
        aria-label="Container terminal"
        data-testid="container-terminal"
        onClick={() => terminal.current?.focus()}
      />
      <p className="mt-2 text-xs text-muted-foreground">
        Keystrokes go straight to the shell, so interactive and full-screen
        programs (for example <code className="font-mono">nano</code> or{' '}
        <code className="font-mono">top</code>) work if the container image
        includes them. If the connection drops, PlayVia reconnects to the same
        shell for up to two minutes. Sessions end after 15 minutes without input
        or after one hour, and every process started in them is stopped.
      </p>
    </div>
  )
}
