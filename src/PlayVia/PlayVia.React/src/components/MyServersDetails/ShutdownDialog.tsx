import { useState, type ReactNode } from 'react'
import type {
  ServerManagementActionsDto,
  ServerShutdownRequest,
} from '../../api/generated/models'
import { Dialog } from '../Common/Dialog'
import { dialogButton } from '../../styles/dialog-styles'

export type ShutdownKind = 'stop' | 'restart'

type Choice = 'warned' | 'graceful' | 'forced'

interface ShutdownDialogProps {
  kind: ShutdownKind | null
  serverName: string
  /** Detailed capabilities when known (details page); the list omits them. */
  actions?: Pick<
    ServerManagementActionsDto,
    | 'gracefulShutdownSupported'
    | 'shutdownCountdownSupported'
    | 'shutdownNotice'
    | 'shutdownWarningSeconds'
    | 'gracefulStopTimeoutSeconds'
    | 'maxWarningMessageLength'
  >
  /**
   * Set when a change (configuration, MOTD, mods, world) needs the restart;
   * it explains why the running server is restarted.
   */
  purpose?: string
  busy?: boolean
  onConfirm: (kind: ShutdownKind, request: ServerShutdownRequest) => void
  onClose: () => void
}

function minutes(seconds: number) {
  const value = Math.round(seconds / 60)
  return `${value} minute${value === 1 ? '' : 's'}`
}

/**
 * Confirms a stop or restart and lets the owner choose how: gracefully after
 * an in-game warning (scheduled and run by the backend, cancellable),
 * gracefully right away, or a forced stop as an explicit fallback.
 */
export function ShutdownDialog({
  kind,
  serverName,
  actions,
  purpose,
  busy = false,
  onConfirm,
  onClose,
}: ShutdownDialogProps) {
  const [choice, setChoice] = useState<Choice>('graceful')
  const [message, setMessage] = useState('')
  if (!kind) return null
  const verb = kind === 'stop' ? 'Stop' : 'Restart'
  const countdownAvailable = actions?.shutdownCountdownSupported === true
  const warningSeconds = actions?.shutdownWarningSeconds ?? 300
  const warning = minutes(warningSeconds)
  const timeout = actions?.gracefulStopTimeoutSeconds ?? 60
  const maxMessage = actions?.maxWarningMessageLength ?? 0
  const messageInvalid =
    choice === 'warned' &&
    // The game's own rules are checked by the backend through its adapter.
    (message.length > maxMessage || /\p{Cc}/u.test(message))

  const close = () => {
    setChoice('graceful')
    setMessage('')
    onClose()
  }

  const confirm = () => {
    onConfirm(kind, {
      mode: choice === 'forced' ? 'immediate' : 'graceful',
      warnPlayers: choice === 'warned',
      ...(choice === 'warned' && message.trim()
        ? { warningMessage: message.trim() }
        : {}),
    })
    setChoice('graceful')
    setMessage('')
  }

  const option = (
    value: Choice,
    title: string,
    description: ReactNode,
    disabled = false,
  ) => (
    <label
      className={`flex items-start gap-2 rounded-md border p-3 ${
        value === 'forced' ? 'border-status-error/30' : 'border-border'
      } ${disabled ? 'opacity-60' : ''}`}
    >
      <input
        type="radio"
        name="shutdown-choice"
        className="mt-1"
        disabled={disabled}
        checked={choice === value}
        onChange={() => setChoice(value)}
      />
      <span>
        <span className="font-medium text-foreground">{title}</span>
        <span className="mt-1 block text-xs">{description}</span>
      </span>
    </label>
  )

  return (
    <Dialog
      open
      title={`${verb} ${serverName}?`}
      onClose={close}
      tone={choice === 'forced' ? 'danger' : 'default'}
      actions={
        <>
          <button type="button" className={dialogButton.cancel} onClick={close}>
            Cancel
          </button>
          <button
            type="button"
            className={
              choice === 'forced' ? dialogButton.danger : dialogButton.primary
            }
            disabled={busy || messageInvalid}
            onClick={confirm}
          >
            {choice === 'warned'
              ? `${verb} in ${warning}`
              : choice === 'forced'
                ? `Force ${kind}`
                : `${verb} gracefully now`}
          </button>
        </>
      }
    >
      {purpose && <p>{purpose}</p>}
      <fieldset className="space-y-2">
        <legend className="sr-only">How to shut down</legend>
        {option(
          'warned',
          `Gracefully, after a ${Math.round(warningSeconds / 60)}-minute warning`,
          <>
            Players get an in-game countdown, then the server saves and{' '}
            {kind === 'stop' ? 'stops' : 'restarts'}. PlayVia runs the schedule,
            so it continues if you close this page; you can cancel it until it
            ends.
            {!countdownAvailable && (
              <span className="mt-1 block text-muted-foreground">
                {actions
                  ? 'Unavailable: this server cannot broadcast in-game messages (requires verified graceful shutdown and game commands on a running server).'
                  : 'Open the server details to schedule a warning.'}
              </span>
            )}
          </>,
          !countdownAvailable,
        )}
        {choice === 'warned' && (
          <label className="block pl-6">
            <span className="mb-1 block text-xs font-medium text-foreground">
              Message to players (optional)
            </span>
            <input
              value={message}
              maxLength={maxMessage || undefined}
              onChange={(event) => setMessage(event.target.value)}
              placeholder="Back in a few minutes with the new map!"
              className="w-full rounded-md border border-border bg-secondary px-3 py-2 text-sm text-foreground"
            />
            <span className="mt-1 block text-[11px] text-muted-foreground">
              Sent with every warning. One line, at most {maxMessage}{' '}
              characters, no formatting codes.
            </span>
          </label>
        )}
        {option(
          'graceful',
          'Gracefully, now',
          <>
            Starts the game&apos;s save-and-stop procedure right away (no
            warning) and waits up to {timeout} seconds for it to finish; a
            server that has not stopped by then is forced to stop, and the
            operation reports it.
            {actions && !actions.gracefulShutdownSupported && (
              <span className="mt-1 block text-status-starting">
                {actions.shutdownNotice}
              </span>
            )}
          </>,
        )}
        {option(
          'forced',
          'Force (fallback)',
          'Kills the server at once without saving. Unsaved game progress can be lost; use this only if a graceful shutdown does not work.',
        )}
      </fieldset>
    </Dialog>
  )
}
