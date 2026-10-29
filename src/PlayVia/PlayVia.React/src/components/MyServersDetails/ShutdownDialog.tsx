import { useState } from 'react'
import type {
  ServerManagementActionsDto,
  ServerShutdownRequest,
  ShutdownMode,
} from '../../api/generated/models'
import { Dialog } from '../Common/Dialog'
import { dialogButton } from '../../styles/dialog-styles'

export type ShutdownKind = 'stop' | 'restart'

interface ShutdownDialogProps {
  kind: ShutdownKind | null
  serverName: string
  /** Detailed capabilities when known (details page); the list omits them. */
  actions?: Pick<
    ServerManagementActionsDto,
    | 'gracefulShutdownSupported'
    | 'shutdownCountdownSupported'
    | 'shutdownNotice'
  >
  busy?: boolean
  onConfirm: (kind: ShutdownKind, request: ServerShutdownRequest) => void
  onClose: () => void
}

/** Confirms a disruptive stop or restart and explains each mode. */
export function ShutdownDialog({
  kind,
  serverName,
  actions,
  busy = false,
  onConfirm,
  onClose,
}: ShutdownDialogProps) {
  const [mode, setMode] = useState<ShutdownMode>('graceful')
  const [warnPlayers, setWarnPlayers] = useState(false)
  if (!kind) return null
  const verb = kind === 'stop' ? 'Stop' : 'Restart'
  const countdownAvailable = actions?.shutdownCountdownSupported === true

  const close = () => {
    setMode('graceful')
    setWarnPlayers(false)
    onClose()
  }

  return (
    <Dialog
      open
      title={`${verb} ${serverName}?`}
      onClose={close}
      tone={mode === 'immediate' ? 'danger' : 'default'}
      actions={
        <>
          <button type="button" className={dialogButton.cancel} onClick={close}>
            Cancel
          </button>
          <button
            type="button"
            className={
              mode === 'immediate' ? dialogButton.danger : dialogButton.primary
            }
            disabled={busy}
            onClick={() => {
              onConfirm(kind, {
                mode,
                warnPlayers: mode === 'graceful' && warnPlayers,
              })
              setMode('graceful')
              setWarnPlayers(false)
            }}
          >
            {verb} {mode === 'immediate' ? 'immediately' : 'gracefully'}
          </button>
        </>
      }
    >
      <fieldset className="space-y-2">
        <legend className="sr-only">Shutdown mode</legend>
        <label className="flex items-start gap-2 rounded-md border border-border p-3">
          <input
            type="radio"
            name="shutdown-mode"
            className="mt-1"
            checked={mode === 'graceful'}
            onChange={() => setMode('graceful')}
          />
          <span>
            <span className="font-medium text-foreground">Graceful</span>
            <span className="mt-1 block text-xs">
              Sends a stop signal and waits up to a minute so the game can save
              and close. This can take a while.
              {actions && !actions.gracefulShutdownSupported && (
                <span className="mt-1 block text-status-starting">
                  {actions.shutdownNotice}
                </span>
              )}
            </span>
          </span>
        </label>
        <label className="flex items-start gap-2 rounded-md border border-border p-3">
          <input
            type="radio"
            name="shutdown-mode"
            className="mt-1"
            checked={mode === 'immediate'}
            onChange={() => {
              setMode('immediate')
              setWarnPlayers(false)
            }}
          />
          <span>
            <span className="font-medium text-foreground">Immediate</span>
            <span className="mt-1 block text-xs">
              Kills the server at once. Unsaved game progress can be lost.
            </span>
          </span>
        </label>
      </fieldset>
      {mode === 'graceful' && (
        <label
          className={`flex items-start gap-2 ${countdownAvailable ? '' : 'opacity-60'}`}
        >
          <input
            type="checkbox"
            className="mt-0.5"
            disabled={!countdownAvailable}
            checked={warnPlayers}
            onChange={(event) => setWarnPlayers(event.target.checked)}
          />
          <span>
            Warn players with a five-minute in-game countdown first. You can
            cancel it while it runs.
            {!countdownAvailable && (
              <span className="mt-1 block text-xs text-muted-foreground">
                {actions
                  ? 'Unavailable: this server cannot broadcast in-game messages (requires verified graceful shutdown and game commands on a running server).'
                  : 'Open the server details to schedule a countdown.'}
              </span>
            )}
          </span>
        </label>
      )}
    </Dialog>
  )
}
