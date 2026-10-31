import { dialogButton } from '../../styles/dialog-styles'
import { Dialog } from '../Common/Dialog'

/** Confirms that a staged mod or world is deleted permanently. */
export function DeleteStagedDialog({
  name,
  what,
  busy,
  onConfirm,
  onClose,
}: {
  /** The staged item; the dialog is closed while null. */
  name: string | null
  what: 'mod' | 'world'
  busy: boolean
  onConfirm: (name: string) => void
  onClose: () => void
}) {
  return (
    <Dialog
      open={name !== null}
      tone="danger"
      title={`Delete ${name ?? ''}?`}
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
            className={dialogButton.danger}
            disabled={busy || name === null}
            onClick={() => name && onConfirm(name)}
          >
            Delete permanently
          </button>
        </>
      }
    >
      <p>
        The staged {what} <span className="font-mono">{name}</span> is removed
        from the server&apos;s staging folder. This cannot be undone. The server
        keeps running; the active {what === 'mod' ? 'mods are' : 'world is'} not
        touched.
      </p>
    </Dialog>
  )
}
