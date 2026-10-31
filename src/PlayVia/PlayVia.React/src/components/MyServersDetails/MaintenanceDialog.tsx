import { dialogButton } from '../../styles/dialog-styles'
import { Dialog } from '../Common/Dialog'

/** Confirms maintenance mode: the server's container without the game. */
export function MaintenanceDialog({
  open,
  serverName,
  busy,
  onConfirm,
  onClose,
}: {
  open: boolean
  serverName: string
  busy: boolean
  onConfirm: () => void
  onClose: () => void
}) {
  return (
    <Dialog
      open={open}
      title={`Start ${serverName} in maintenance mode?`}
      onClose={onClose}
      actions={
        <>
          <button
            type="button"
            className={dialogButton.cancel}
            onClick={onClose}
          >
            Cancel
          </button>
          <button
            type="button"
            className={dialogButton.primary}
            disabled={busy}
            onClick={onConfirm}
          >
            Start maintenance mode
          </button>
        </>
      }
    >
      <p>
        The server&apos;s container starts with its files but without the game,
        and no game ports are opened. Use the Command Line CLI and the File
        Manager to look at logs or remove what keeps the server from starting
        (for example a mod).
      </p>
      <p className="text-xs text-muted-foreground">
        Starting the server ends maintenance mode automatically; you can also
        end it without starting the server.
      </p>
    </Dialog>
  )
}
