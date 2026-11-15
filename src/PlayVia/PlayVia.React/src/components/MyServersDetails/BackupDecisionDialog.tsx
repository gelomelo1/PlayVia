import { useState, type ReactNode } from 'react'
import type { BackupDecision } from '../../api/generated/models'
import { Dialog } from '../Common/Dialog'
import { dialogButton } from '../../styles/dialog-styles'

interface BackupDecisionDialogProps {
  open: boolean
  /** What will change, e.g. "Activate example-mod". */
  title: string
  /** The specific consequences of this change for persistent data. */
  consequences: string
  confirmLabel: string
  busy?: boolean
  /** Extra inputs of the change (for example a name); shown before the backup choice. */
  children?: ReactNode
  /** False while those inputs are invalid. */
  canConfirm?: boolean
  onConfirm: (backup: BackupDecision) => void
  onClose: () => void
}

/**
 * Backup choice before a change to persistent data. The backup is a mock;
 * continuing without it requires a second, explicit confirmation.
 */
export function BackupDecisionDialog({
  open,
  title,
  consequences,
  confirmLabel,
  busy = false,
  children,
  canConfirm = true,
  onConfirm,
  onClose,
}: BackupDecisionDialogProps) {
  const [backupRequested, setBackupRequested] = useState(false)
  const [confirmingWithoutBackup, setConfirmingWithoutBackup] = useState(false)

  const close = () => {
    setBackupRequested(false)
    setConfirmingWithoutBackup(false)
    onClose()
  }

  const submit = (decision: BackupDecision) => {
    setConfirmingWithoutBackup(false)
    setBackupRequested(false)
    onConfirm(decision)
  }

  if (confirmingWithoutBackup) {
    return (
      <Dialog
        open={open}
        title="Continue without a backup?"
        tone="danger"
        onClose={close}
        actions={
          <>
            <button
              type="button"
              className={dialogButton.cancel}
              onClick={() => setConfirmingWithoutBackup(false)}
            >
              Go back
            </button>
            <button
              type="button"
              className={dialogButton.danger}
              disabled={busy}
              onClick={() =>
                submit({ backupRequested: false, proceedWithoutBackup: true })
              }
            >
              Continue without backup
            </button>
          </>
        }
      >
        <p>
          No backup has been requested. {consequences} This change may be
          difficult or impossible to reverse.
        </p>
      </Dialog>
    )
  }

  return (
    <Dialog
      open={open}
      title={title}
      onClose={close}
      actions={
        <>
          <button type="button" className={dialogButton.cancel} onClick={close}>
            Cancel
          </button>
          <button
            type="button"
            className={dialogButton.primary}
            disabled={busy || !canConfirm}
            onClick={() =>
              backupRequested
                ? submit({ backupRequested: true, proceedWithoutBackup: false })
                : setConfirmingWithoutBackup(true)
            }
          >
            {confirmLabel}
          </button>
        </>
      }
    >
      <p>{consequences}</p>
      {children}
      <label className="flex items-start gap-2 rounded-md border border-border bg-secondary/50 p-3">
        <input
          type="checkbox"
          className="mt-0.5"
          checked={backupRequested}
          onChange={(event) => setBackupRequested(event.target.checked)}
        />
        <span>
          <span className="font-medium text-foreground">
            Request a backup first
          </span>
          <span className="mt-1 block text-xs text-status-starting">
            Mock: backups are not implemented yet. PlayVia only records the
            request; no data is copied and nothing can be restored.
          </span>
        </span>
      </label>
    </Dialog>
  )
}
