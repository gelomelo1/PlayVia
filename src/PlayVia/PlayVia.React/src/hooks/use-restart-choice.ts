import { useCallback, useState } from 'react'
import type {
  ServerRestartOptions,
  ServerShutdownRequest,
} from '../api/generated/models'

interface PendingRestart {
  purpose: string
  apply: (restart: ServerRestartOptions | undefined) => void
}

/**
 * The restart confirmation of a change that restarts a running server
 * (configuration, MOTD, mods, world): the same choices as the Restart
 * button. A stopped server needs no restart, so the change is applied
 * directly. Render ShutdownDialog with kind 'restart' while pending is set.
 */
export function useRestartChoice() {
  const [pending, setPending] = useState<PendingRestart | null>(null)

  const request = useCallback(
    (running: boolean, purpose: string, apply: PendingRestart['apply']) => {
      if (running) setPending({ purpose, apply })
      else apply(undefined)
    },
    [],
  )

  const confirm = useCallback(
    (_: unknown, shutdown: ServerShutdownRequest) => {
      const current = pending
      setPending(null)
      current?.apply({
        mode: shutdown.mode,
        warnPlayers: shutdown.warnPlayers,
        warningMessage: shutdown.warningMessage ?? null,
      })
    },
    [pending],
  )

  const close = useCallback(() => setPending(null), [])

  return { pending, request, confirm, close }
}
