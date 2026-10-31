import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import {
  getGetApiMyServersServerIdFilesTextQueryKey,
  useGetApiMyServersServerIdFilesText,
  usePutApiMyServersServerIdFilesText,
} from '../../api/generated/server-files/server-files'
import { dialogButton } from '../../styles/dialog-styles'
import { describeProblem } from '../../utils/server-content'
import { formatBytes } from '../../utils/format'
import { Dialog } from '../Common/Dialog'

/** Asks for a root-relative path (a new name, or a destination to move to). */
export function FilePathDialog({
  open,
  title,
  label,
  initial,
  confirmLabel,
  validate,
  busy,
  onConfirm,
  onClose,
}: {
  open: boolean
  title: string
  label: string
  initial: string
  confirmLabel: string
  validate: (value: string) => string | null
  busy: boolean
  onConfirm: (value: string) => void
  onClose: () => void
}) {
  const [value, setValue] = useState(initial)
  const error = validate(value)
  return (
    <Dialog
      open={open}
      title={title}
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
            disabled={busy || error !== null}
            onClick={() => onConfirm(value)}
          >
            {confirmLabel}
          </button>
        </>
      }
    >
      <label className="block">
        <span className="mb-1 block font-medium text-foreground">{label}</span>
        <input
          value={value}
          autoFocus
          spellCheck={false}
          onChange={(event) => setValue(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter' && error === null && !busy)
              onConfirm(value)
          }}
          className="w-full rounded-md border border-border bg-secondary px-3 py-2 font-mono text-sm text-foreground"
        />
      </label>
      {error && value !== initial && (
        <p className="text-xs text-status-error">{error}</p>
      )}
    </Dialog>
  )
}

/**
 * Views and edits a UTF-8 text file. Saving sends the version that was
 * opened; the backend refuses it if the file changed meanwhile.
 */
export function FileTextEditorDialog({
  serverId,
  root,
  path,
  readOnly,
  readOnlyReason,
  onSaved,
  onClose,
}: {
  serverId: string
  root: string
  path: string
  readOnly: boolean
  readOnlyReason: string | null
  onSaved: (message: string) => void
  onClose: () => void
}) {
  const queryClient = useQueryClient()
  const file = useGetApiMyServersServerIdFilesText(
    serverId,
    { root, path },
    { query: { retry: false, staleTime: 0, gcTime: 0 } },
  )
  const save = usePutApiMyServersServerIdFilesText()
  const [edited, setEdited] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const data = file.data
  const content = edited ?? data?.content ?? ''
  const dirty = edited !== null && edited !== data?.content

  const submit = async () => {
    if (!data) return
    setError(null)
    try {
      const result = await save.mutateAsync({
        serverId,
        data: { root, path, content, expectedVersion: data.version },
      })
      setEdited(null)
      await queryClient.invalidateQueries({
        queryKey: getGetApiMyServersServerIdFilesTextQueryKey(serverId, {
          root,
          path,
        }),
      })
      onSaved(result.message)
    } catch (failure) {
      setError(describeProblem(failure, 'The file could not be saved.'))
    }
  }

  return (
    <Dialog
      open
      size="wide"
      title={path}
      onClose={onClose}
      actions={
        <>
          <button
            type="button"
            className={dialogButton.cancel}
            onClick={onClose}
          >
            {dirty ? 'Discard changes' : 'Close'}
          </button>
          {!readOnly && (
            <button
              type="button"
              className={dialogButton.primary}
              disabled={!dirty || save.isPending || !data}
              onClick={() => void submit()}
            >
              {save.isPending ? 'Saving…' : 'Save'}
            </button>
          )}
        </>
      }
    >
      {file.isPending ? (
        <div
          className="h-72 animate-pulse rounded bg-secondary"
          role="status"
          aria-label="Loading file"
        />
      ) : !data ? (
        <p className="text-sm text-status-error">
          {describeProblem(file.error, 'The file could not be opened.')}
        </p>
      ) : (
        <>
          <p className="text-xs text-muted-foreground">
            {formatBytes(data.sizeBytes)} · UTF-8 text
            {readOnly && readOnlyReason
              ? ` · Read-only: ${readOnlyReason}`
              : ''}
          </p>
          {data.notice && (
            <p className="rounded-md border border-status-starting/30 bg-status-starting/5 p-2 text-xs text-secondary-foreground">
              {data.notice}
            </p>
          )}
          <label className="sr-only" htmlFor="file-editor">
            File content
          </label>
          <textarea
            id="file-editor"
            value={content}
            readOnly={readOnly}
            spellCheck={false}
            onChange={(event) => setEdited(event.target.value)}
            className="h-[26rem] w-full resize-y rounded-md border border-border bg-background p-3 font-mono text-xs text-foreground"
          />
          {error && <p className="text-sm text-status-error">{error}</p>}
        </>
      )}
    </Dialog>
  )
}
