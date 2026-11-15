import { useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import type { AxiosProgressEvent } from 'axios'
import {
  getApiMyServersServerIdFilesDownload,
  postApiMyServersServerIdFilesUpload,
  useGetApiMyServersServerIdFiles,
  usePostApiMyServersServerIdFilesDelete,
  usePostApiMyServersServerIdFilesDirectories,
  usePostApiMyServersServerIdFilesMove,
} from '../../api/generated/server-files/server-files'
import type {
  RuntimeCapabilityDto,
  ServerFileEntryDto,
} from '../../api/generated/models'
import { dialogButton } from '../../styles/dialog-styles'
import type { DetailsNotice } from '../../types/server-details'
import { formatBytes, formatDateTime } from '../../utils/format'
import { describeProblem } from '../../utils/server-content'
import {
  isValidFileName,
  joinPath,
  parentPath,
  pathCrumbs,
  saveBlob,
} from '../../utils/server-files'
import { invalidateServerQueries } from '../../utils/server-queries'
import { Dialog } from '../Common/Dialog'
import { FilePathDialog, FileTextEditorDialog } from './FileManagerDialogs'
import { FileManagerTree } from './FileManagerTree'

interface Transfer {
  id: number
  kind: 'upload' | 'download'
  name: string
  loaded: number
  total: number | null
  state: 'active' | 'done' | 'failed'
  message?: string
}

type Action =
  | { kind: 'folder' }
  | { kind: 'rename' | 'move' | 'delete'; entry: ServerFileEntryDto }
  | { kind: 'edit'; entry: ServerFileEntryDto }
  | { kind: 'overwrite'; files: File[] }

const TYPE_LABELS: Record<ServerFileEntryDto['type'], string> = {
  file: 'File',
  directory: 'Folder',
  symbolicLink: 'Link',
  other: 'Special',
}

function validatePath(value: string) {
  const parts = value.split('/')
  return parts.every(isValidFileName)
    ? null
    : 'Use names separated by "/", without "..", control characters or a leading "/".'
}

/**
 * An SFTP-like file manager of the server's persistent storage: a folder
 * tree, the selected folder's listing, uploads and downloads with progress,
 * folders, rename and move, delete with confirmation, and a text editor. It
 * is a capability of the hosting runtime and also works while the server is
 * stopped. The backend resolves the storage (the server's volumes), confines
 * every path to it and runs every operation as the unprivileged file user.
 */
export function MyServersFileManagerSection({
  serverId,
  capability,
  onNotice,
}: {
  serverId: string
  capability: RuntimeCapabilityDto
  onNotice: (notice: DetailsNotice) => void
}) {
  const queryClient = useQueryClient()
  const [root, setRoot] = useState<string | null>(null)
  const [path, setPath] = useState('')
  const [action, setAction] = useState<Action | null>(null)
  const [transfers, setTransfers] = useState<Transfer[]>([])
  const nextTransfer = useRef(0)
  const fileInput = useRef<HTMLInputElement>(null)
  const available = capability.availability === 'available'

  const listing = useGetApiMyServersServerIdFiles(
    serverId,
    root === null ? { path } : { root, path },
    { query: { enabled: available, retry: false, staleTime: 5_000 } },
  )
  const data = listing.data
  const activeRoot = root ?? data?.root ?? null
  const createFolder = usePostApiMyServersServerIdFilesDirectories()
  const move = usePostApiMyServersServerIdFilesMove()
  const remove = usePostApiMyServersServerIdFilesDelete()
  const busy = createFolder.isPending || move.isPending || remove.isPending
  const blocked = data?.changesBlocked ?? true
  const blockedReason = data?.changesBlockedReason ?? null
  const limits = data?.limits

  const refresh = () => invalidateServerQueries(queryClient, serverId)

  const run = async (
    work: () => Promise<{ message: string }>,
    failure: string,
  ) => {
    try {
      const result = await work()
      onNotice({ tone: 'success', message: result.message })
    } catch (error) {
      onNotice({ tone: 'error', message: describeProblem(error, failure) })
    } finally {
      setAction(null)
      await refresh()
    }
  }

  const track = (transfer: Omit<Transfer, 'id'>) => {
    const id = nextTransfer.current++
    setTransfers((current) => [...current.slice(-5), { ...transfer, id }])
    return (update: Partial<Transfer>) =>
      setTransfers((current) =>
        current.map((item) => (item.id === id ? { ...item, ...update } : item)),
      )
  }

  const progress =
    (update: (change: Partial<Transfer>) => void) =>
    (event: AxiosProgressEvent) =>
      update({ loaded: event.loaded, total: event.total ?? null })

  const upload = async (files: File[], overwrite: boolean) => {
    if (!activeRoot || !limits) return
    for (const file of files) {
      if (file.size > limits.maxUploadBytes) {
        onNotice({
          tone: 'error',
          message: `${file.name} is larger than the ${formatBytes(limits.maxUploadBytes)} upload limit.`,
        })
        continue
      }

      const update = track({
        kind: 'upload',
        name: file.name,
        loaded: 0,
        total: file.size,
        state: 'active',
      })
      try {
        const result = await postApiMyServersServerIdFilesUpload(
          serverId,
          { file, root: activeRoot, directory: path, overwrite },
          { onUploadProgress: progress(update) },
        )
        update({ state: 'done', loaded: file.size, message: result.message })
      } catch (error) {
        update({
          state: 'failed',
          message: describeProblem(error, 'The upload failed.'),
        })
      }
    }

    await refresh()
  }

  const download = async (entry: ServerFileEntryDto) => {
    if (!activeRoot) return
    const update = track({
      kind: 'download',
      name: entry.name,
      loaded: 0,
      total: entry.sizeBytes,
      state: 'active',
    })
    try {
      const blob = await getApiMyServersServerIdFilesDownload(
        serverId,
        { root: activeRoot, path: entry.path },
        { onDownloadProgress: progress(update) },
      )
      saveBlob(blob, entry.name)
      update({ state: 'done', loaded: blob.size, total: blob.size })
    } catch (error) {
      update({
        state: 'failed',
        message: describeProblem(error, 'The download failed.'),
      })
    }
  }

  const chooseUploads = (files: File[]) => {
    const existing = new Set(data?.entries.map((entry) => entry.name))
    if (files.some((file) => existing.has(file.name))) {
      setAction({ kind: 'overwrite', files })
    } else {
      void upload(files, false)
    }
  }

  const open = (entry: ServerFileEntryDto) => {
    if (entry.type === 'directory' || entry.isDirectoryLink) {
      setPath(entry.path)
    } else if (entry.type === 'file' && !entry.protected) {
      setAction({ kind: 'edit', entry })
    }
  }

  if (!available) {
    return (
      <div className="rounded-lg border border-border bg-card p-4">
        <h3 className="font-display text-base font-semibold text-foreground">
          File Manager
        </h3>
        <p
          className="mt-2 rounded-md border border-border bg-secondary/40 p-3 text-sm text-secondary-foreground"
          role="note"
        >
          <span className="font-medium text-foreground">Unavailable: </span>
          {capability.reason ??
            "The runtime cannot provide access to this server's files."}
        </p>
      </div>
    )
  }

  const entries = data?.entries ?? []
  const rootLabel =
    data?.roots.find((item) => item.id === activeRoot)?.containerPath ?? '/'
  const pending = transfers.some((transfer) => transfer.state === 'active')

  return (
    <div className="rounded-lg border border-border bg-card p-4">
      <div className="mb-3 flex flex-wrap items-start justify-between gap-2">
        <div>
          <h3 className="font-display text-base font-semibold text-foreground">
            File Manager
          </h3>
          <p className="text-xs text-muted-foreground">
            The server&apos;s persistent storage (its volumes), as the game sees
            it inside the container. Files elsewhere in the container come from
            its image and are recreated, so they are not shown.
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {data && data.roots.length > 1 && (
            <label className="text-xs text-muted-foreground">
              Volume{' '}
              <select
                value={activeRoot ?? ''}
                onChange={(event) => {
                  setRoot(event.target.value)
                  setPath('')
                }}
                className="rounded border border-border bg-secondary px-2 py-1 text-xs text-foreground"
              >
                {data.roots.map((item) => (
                  <option key={item.id} value={item.id}>
                    {item.containerPath} ({item.id})
                  </option>
                ))}
              </select>
            </label>
          )}
          <button
            type="button"
            onClick={() => void refresh()}
            className="rounded-md border border-border bg-secondary px-3 py-1.5 text-xs font-medium text-secondary-foreground hover:text-foreground"
          >
            Refresh
          </button>
          <button
            type="button"
            disabled={blocked || !data}
            onClick={() => setAction({ kind: 'folder' })}
            className="rounded-md border border-border bg-secondary px-3 py-1.5 text-xs font-medium text-secondary-foreground hover:text-foreground disabled:opacity-50"
          >
            New folder…
          </button>
          <button
            type="button"
            disabled={blocked || !data}
            onClick={() => fileInput.current?.click()}
            className="rounded-md bg-primary px-3 py-1.5 text-xs font-semibold text-primary-foreground disabled:opacity-50"
          >
            Upload files…
          </button>
          <input
            ref={fileInput}
            type="file"
            multiple
            className="hidden"
            aria-label="Files to upload"
            onChange={(event) => {
              const files = Array.from(event.target.files ?? [])
              event.target.value = ''
              if (files.length > 0) chooseUploads(files)
            }}
          />
        </div>
      </div>

      {data?.serverRunning && (
        <p className="mb-2 rounded-md border border-status-starting/30 bg-status-starting/5 p-2 text-xs text-secondary-foreground">
          The server is running. It may overwrite or lock files it uses (for
          example its world data or configuration files); stop it before editing
          them.
        </p>
      )}
      {blocked && blockedReason && (
        <p className="mb-2 text-xs text-status-starting" role="status">
          {blockedReason}
        </p>
      )}

      <nav
        aria-label="Path"
        className="mb-2 flex flex-wrap items-center gap-1 font-mono text-xs"
      >
        <button
          type="button"
          onClick={() => setPath('')}
          className="rounded px-1 text-primary hover:underline"
        >
          {rootLabel}
        </button>
        {pathCrumbs(path).map((crumb) => (
          <span key={crumb.path} className="flex items-center gap-1">
            <span className="text-muted-foreground">/</span>
            <button
              type="button"
              onClick={() => setPath(crumb.path)}
              className="rounded px-1 text-primary hover:underline"
            >
              {crumb.name}
            </button>
          </span>
        ))}
      </nav>

      <div className="grid grid-cols-1 gap-3 md:grid-cols-[14rem_1fr]">
        <div className="max-h-[28rem] overflow-auto rounded-md border border-border bg-background p-2">
          {activeRoot ? (
            <FileManagerTree
              key={activeRoot}
              serverId={serverId}
              root={activeRoot}
              rootLabel={rootLabel}
              selected={path}
              onSelect={setPath}
            />
          ) : (
            <p className="text-xs text-muted-foreground">Loading…</p>
          )}
        </div>

        <div className="min-w-0 overflow-auto rounded-md border border-border">
          {listing.isPending ? (
            <div
              className="h-48 animate-pulse bg-secondary/40"
              role="status"
              aria-label="Loading files"
            />
          ) : !data ? (
            <div className="p-3 text-sm text-status-error">
              <p>
                {describeProblem(
                  listing.error,
                  'The folder could not be listed.',
                )}
              </p>
              {path && (
                <button
                  type="button"
                  onClick={() => setPath(parentPath(path))}
                  className="mt-2 text-xs text-primary hover:underline"
                >
                  Go to the parent folder
                </button>
              )}
            </div>
          ) : (
            <table className="w-full text-left text-sm" aria-label="Files">
              <thead className="bg-secondary/50 text-xs text-muted-foreground">
                <tr>
                  <th className="px-3 py-2 font-medium">Name</th>
                  <th className="px-3 py-2 font-medium">Type</th>
                  <th className="px-3 py-2 text-right font-medium">Size</th>
                  <th className="hidden px-3 py-2 font-medium lg:table-cell">
                    Modified
                  </th>
                  <th className="px-3 py-2 text-right font-medium">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border/60">
                {path && (
                  <tr>
                    <td colSpan={5} className="px-3 py-1.5">
                      <button
                        type="button"
                        onClick={() => setPath(parentPath(path))}
                        className="font-mono text-xs text-primary hover:underline"
                      >
                        ..
                      </button>
                    </td>
                  </tr>
                )}
                {entries.length === 0 && (
                  <tr>
                    <td
                      colSpan={5}
                      className="px-3 py-4 text-sm text-muted-foreground"
                    >
                      This folder is empty.
                    </td>
                  </tr>
                )}
                {entries.map((entry) => {
                  const folder =
                    entry.type === 'directory' || entry.isDirectoryLink
                  return (
                    <tr key={entry.name} className="hover:bg-secondary/30">
                      <td className="max-w-0 px-3 py-1.5">
                        <button
                          type="button"
                          onClick={() => open(entry)}
                          disabled={
                            entry.protected ||
                            entry.type === 'other' ||
                            (entry.type === 'symbolicLink' &&
                              !entry.isDirectoryLink)
                          }
                          className="block max-w-full truncate text-left font-mono text-xs text-foreground hover:underline disabled:no-underline disabled:opacity-70"
                          title={entry.path}
                        >
                          {folder ? `${entry.name}/` : entry.name}
                        </button>
                        {entry.protected && (
                          <span className="text-[11px] text-status-starting">
                            Protected: holds credentials
                          </span>
                        )}
                      </td>
                      <td className="whitespace-nowrap px-3 py-1.5 text-xs text-muted-foreground">
                        {TYPE_LABELS[entry.type]}
                      </td>
                      <td className="whitespace-nowrap px-3 py-1.5 text-right font-mono text-xs text-muted-foreground">
                        {entry.sizeBytes !== null
                          ? formatBytes(entry.sizeBytes)
                          : ''}
                      </td>
                      <td className="hidden whitespace-nowrap px-3 py-1.5 text-xs text-muted-foreground lg:table-cell">
                        {entry.modifiedAt
                          ? formatDateTime(entry.modifiedAt)
                          : ''}
                      </td>
                      <td className="whitespace-nowrap px-3 py-1.5 text-right">
                        <div className="inline-flex gap-1">
                          {entry.type === 'file' && !entry.protected && (
                            <button
                              type="button"
                              onClick={() => void download(entry)}
                              className="rounded border border-border px-2 py-0.5 text-[11px] text-secondary-foreground hover:text-foreground"
                            >
                              Download
                            </button>
                          )}
                          {!entry.protected && (
                            <>
                              <button
                                type="button"
                                disabled={blocked}
                                onClick={() =>
                                  setAction({ kind: 'rename', entry })
                                }
                                className="rounded border border-border px-2 py-0.5 text-[11px] text-secondary-foreground hover:text-foreground disabled:opacity-50"
                              >
                                Rename
                              </button>
                              <button
                                type="button"
                                disabled={blocked}
                                onClick={() =>
                                  setAction({ kind: 'move', entry })
                                }
                                className="rounded border border-border px-2 py-0.5 text-[11px] text-secondary-foreground hover:text-foreground disabled:opacity-50"
                              >
                                Move
                              </button>
                              <button
                                type="button"
                                disabled={blocked}
                                onClick={() =>
                                  setAction({ kind: 'delete', entry })
                                }
                                className="rounded border border-status-error/40 px-2 py-0.5 text-[11px] text-status-error hover:bg-status-error/10 disabled:opacity-50"
                              >
                                Delete
                              </button>
                            </>
                          )}
                        </div>
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          )}
          {data?.truncated && (
            <p className="border-t border-border px-3 py-2 text-xs text-status-starting">
              Only the first {data.limits.maxEntries} entries are shown. Use the
              terminal to work with larger folders.
            </p>
          )}
        </div>
      </div>

      {transfers.length > 0 && (
        <section aria-label="Transfers" className="mt-3 space-y-1.5">
          <h4 className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
            Transfers{pending ? ' (in progress)' : ''}
          </h4>
          {transfers.map((transfer) => {
            const percent =
              transfer.total && transfer.total > 0
                ? Math.min(
                    100,
                    Math.round((transfer.loaded / transfer.total) * 100),
                  )
                : null
            return (
              <div
                key={transfer.id}
                className="rounded-md border border-border px-3 py-1.5 text-xs"
              >
                <div className="flex justify-between gap-2">
                  <span className="truncate font-mono text-foreground">
                    {transfer.kind === 'upload' ? '↑' : '↓'} {transfer.name}
                  </span>
                  <span
                    className={
                      transfer.state === 'failed'
                        ? 'text-status-error'
                        : transfer.state === 'done'
                          ? 'text-status-running'
                          : 'text-muted-foreground'
                    }
                  >
                    {transfer.state === 'active'
                      ? `${formatBytes(transfer.loaded)}${transfer.total ? ` of ${formatBytes(transfer.total)}` : ''}`
                      : transfer.state === 'done'
                        ? 'Done'
                        : 'Failed'}
                  </span>
                </div>
                {transfer.state === 'active' && (
                  <div
                    className="mt-1 h-1 overflow-hidden rounded-full bg-secondary"
                    role="progressbar"
                    aria-label={`${transfer.kind === 'upload' ? 'Uploading' : 'Downloading'} ${transfer.name}`}
                    aria-valuemin={0}
                    aria-valuemax={100}
                    aria-valuenow={percent ?? undefined}
                  >
                    <div
                      className="h-full rounded-full bg-primary transition-all"
                      style={{ width: `${percent ?? 100}%` }}
                    />
                  </div>
                )}
                {transfer.state === 'failed' && transfer.message && (
                  <p className="mt-0.5 text-status-error">{transfer.message}</p>
                )}
              </div>
            )
          })}
        </section>
      )}

      {limits && (
        <p className="mt-2 text-[11px] text-muted-foreground">
          Uploads up to {formatBytes(limits.maxUploadBytes)}, downloads up to{' '}
          {formatBytes(limits.maxDownloadBytes)}, text editing up to{' '}
          {formatBytes(limits.maxTextBytes)}. Files that hold credentials are
          protected or shown with their secrets hidden.
        </p>
      )}

      {action?.kind === 'folder' && activeRoot && (
        <FilePathDialog
          open
          title="New folder"
          label={`Name of the new folder in /${path}`}
          initial=""
          confirmLabel="Create folder"
          validate={(value) =>
            isValidFileName(value) ? null : 'Enter a valid folder name.'
          }
          busy={busy}
          onClose={() => setAction(null)}
          onConfirm={(name) =>
            void run(
              () =>
                createFolder.mutateAsync({
                  serverId,
                  data: { root: activeRoot, path: joinPath(path, name) },
                }),
              'The folder could not be created',
            )
          }
        />
      )}

      {(action?.kind === 'rename' || action?.kind === 'move') && activeRoot && (
        <FilePathDialog
          open
          title={
            action.kind === 'rename'
              ? `Rename ${action.entry.name}`
              : `Move ${action.entry.name}`
          }
          label={
            action.kind === 'rename'
              ? 'New name'
              : `New path inside ${rootLabel}`
          }
          initial={
            action.kind === 'rename' ? action.entry.name : action.entry.path
          }
          confirmLabel={action.kind === 'rename' ? 'Rename' : 'Move'}
          validate={
            action.kind === 'rename'
              ? (value) =>
                  isValidFileName(value) ? null : 'Enter a valid name.'
              : validatePath
          }
          busy={busy}
          onClose={() => setAction(null)}
          onConfirm={(value) =>
            void run(
              () =>
                move.mutateAsync({
                  serverId,
                  data: {
                    root: activeRoot,
                    from: action.entry.path,
                    to:
                      action.kind === 'rename'
                        ? joinPath(parentPath(action.entry.path), value)
                        : value,
                  },
                }),
              'The file could not be moved',
            )
          }
        />
      )}

      {action?.kind === 'delete' && activeRoot && (
        <Dialog
          open
          tone="danger"
          title={`Delete ${action.entry.name}?`}
          onClose={() => setAction(null)}
          actions={
            <>
              <button
                type="button"
                className={dialogButton.cancel}
                onClick={() => setAction(null)}
              >
                Cancel
              </button>
              <button
                type="button"
                className={dialogButton.danger}
                disabled={busy}
                onClick={() =>
                  void run(
                    () =>
                      remove.mutateAsync({
                        serverId,
                        data: { root: activeRoot, path: action.entry.path },
                      }),
                    'The file could not be deleted',
                  )
                }
              >
                Delete permanently
              </button>
            </>
          }
        >
          <p>
            <span className="font-mono">/{action.entry.path}</span>{' '}
            {action.entry.type === 'directory'
              ? 'and everything in it will be deleted.'
              : 'will be deleted.'}{' '}
            This cannot be undone; PlayVia keeps no copy.
          </p>
        </Dialog>
      )}

      {action?.kind === 'overwrite' && (
        <Dialog
          open
          title="Replace existing files?"
          onClose={() => setAction(null)}
          actions={
            <>
              <button
                type="button"
                className={dialogButton.cancel}
                onClick={() => setAction(null)}
              >
                Cancel
              </button>
              <button
                type="button"
                className={dialogButton.primary}
                onClick={() => {
                  const files = action.files
                  setAction(null)
                  void upload(files, true)
                }}
              >
                Replace
              </button>
            </>
          }
        >
          <p>
            Files with these names already exist in /{path} and will be
            replaced:{' '}
            <span className="font-mono">
              {action.files.map((file) => file.name).join(', ')}
            </span>
          </p>
        </Dialog>
      )}

      {action?.kind === 'edit' && activeRoot && (
        <FileTextEditorDialog
          serverId={serverId}
          root={activeRoot}
          path={action.entry.path}
          readOnly={blocked}
          readOnlyReason={blockedReason}
          onClose={() => setAction(null)}
          onSaved={(message) => {
            onNotice({ tone: 'success', message })
            void refresh()
          }}
        />
      )}
    </div>
  )
}
