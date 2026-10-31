import { useCallback, useEffect, useRef, useState } from 'react'
import type {
  ServerSessionClientMessage,
  ServerSessionServerMessage,
} from './generated/models'

/**
 * Real-time sessions of the server consoles (WebSocket, JSON frames). REST
 * and the generated hooks remain the control plane; these sockets carry only
 * the interactive stream. Frame types are generated from the API schema.
 */
export type ServerSessionKind = 'terminal' | 'console'

export type ServerSessionStatus =
  'idle' | 'connecting' | 'open' | 'reconnecting' | 'closed'

const MAX_RECONNECT_ATTEMPTS = 5

/** A terminal's size in character cells. */
export interface TerminalSize {
  columns: number
  rows: number
}

export function serverSessionUrl(
  serverId: string,
  kind: ServerSessionKind,
  sessionId?: string | null,
  size?: TerminalSize | null,
) {
  const scheme = window.location.protocol === 'https:' ? 'wss' : 'ws'
  const query = new URLSearchParams()
  if (sessionId) query.set('sessionId', sessionId)
  if (size) {
    query.set('columns', String(size.columns))
    query.set('rows', String(size.rows))
  }
  const search = query.toString() ? `?${query.toString()}` : ''
  return `${scheme}://${window.location.host}/api/my-servers/${serverId}/${kind}/session${search}`
}

interface UseServerSessionOptions {
  serverId: string
  kind: ServerSessionKind
  onMessage: (message: ServerSessionServerMessage) => void
  /** The terminal's current size, sent when a terminal session (re)connects. */
  getSize?: () => TerminalSize | null
}

/**
 * One persistent session. A connection that drops unexpectedly is retried
 * with backoff; a terminal reconnects to the same shell with its session ID
 * (the backend replays buffered output). An Exit frame or disconnect() ends
 * the session without retrying.
 */
export function useServerSession({
  serverId,
  kind,
  onMessage,
  getSize,
}: UseServerSessionOptions) {
  const [status, setStatus] = useState<ServerSessionStatus>('idle')
  const socket = useRef<WebSocket | null>(null)
  const sessionId = useRef<string | null>(null)
  const ended = useRef(false)
  const attempts = useRef(0)
  const retryTimer = useRef<number | undefined>(undefined)
  const handler = useRef(onMessage)
  const size = useRef(getSize)
  // Retries call the latest open() through a ref.
  const reopen = useRef<() => void>(() => {})
  useEffect(() => {
    handler.current = onMessage
    size.current = getSize
  }, [onMessage, getSize])

  const open = useCallback(() => {
    window.clearTimeout(retryTimer.current)
    const ws = new WebSocket(
      serverSessionUrl(serverId, kind, sessionId.current, size.current?.()),
    )
    socket.current = ws
    ws.onmessage = (event) => {
      let message: ServerSessionServerMessage
      try {
        message = JSON.parse(String(event.data)) as ServerSessionServerMessage
      } catch {
        return
      }
      if (message.event === 'ready') {
        attempts.current = 0
        if (message.sessionId) sessionId.current = message.sessionId
        setStatus('open')
      }
      if (message.event === 'exit') {
        ended.current = true
        sessionId.current = null
      }
      handler.current(message)
    }
    ws.onclose = () => {
      if (socket.current !== ws) return
      socket.current = null
      if (ended.current || attempts.current >= MAX_RECONNECT_ATTEMPTS) {
        setStatus('closed')
        return
      }
      attempts.current += 1
      setStatus('reconnecting')
      retryTimer.current = window.setTimeout(
        () => reopen.current(),
        Math.min(1000 * 2 ** (attempts.current - 1), 10_000),
      )
    }
  }, [kind, serverId])
  useEffect(() => {
    reopen.current = open
  }, [open])

  const connect = useCallback(() => {
    if (socket.current) return
    ended.current = false
    attempts.current = 0
    sessionId.current = null
    setStatus('connecting')
    open()
  }, [open])

  const disconnect = useCallback(() => {
    ended.current = true
    window.clearTimeout(retryTimer.current)
    const ws = socket.current
    socket.current = null
    sessionId.current = null
    if (ws && ws.readyState === WebSocket.OPEN) {
      const terminate: ServerSessionClientMessage = { action: 'terminate' }
      ws.send(JSON.stringify(terminate))
    }
    ws?.close()
    setStatus((current) => (current === 'idle' ? 'idle' : 'closed'))
  }, [])

  const send = useCallback((message: ServerSessionClientMessage) => {
    const ws = socket.current
    if (!ws || ws.readyState !== WebSocket.OPEN) return false
    ws.send(JSON.stringify(message))
    return true
  }, [])

  // Leaving the page closes the connection; a terminal's shell then ends
  // after the backend's reconnect grace period.
  useEffect(
    () => () => {
      ended.current = true
      window.clearTimeout(retryTimer.current)
      socket.current?.close()
      socket.current = null
    },
    [],
  )

  return { status, connect, disconnect, send }
}
