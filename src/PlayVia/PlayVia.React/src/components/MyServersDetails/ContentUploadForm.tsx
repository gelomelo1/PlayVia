import { useId, useRef, useState, type ReactNode } from 'react'
import type { ContentUploadLimitsDto } from '../../api/generated/models'
import { formatBytes } from '../../utils/format'
import { checkArchive } from '../../utils/server-content'

interface ContentUploadFormProps {
  label: string
  /** What the archive must contain, in the game's terms (from the backend). */
  hint?: string | null
  limits: ContentUploadLimitsDto
  disabled: boolean
  /** True while a request of the server is in progress (see ContentTaskStatus). */
  busy: boolean
  /** Extra inputs (for example a world name); return false to block submission. */
  children?: ReactNode
  canSubmit?: boolean
  /** Starts the upload; false when it was not started. */
  onUpload: (file: File) => boolean
}

export function ContentUploadForm({
  label,
  hint,
  limits,
  disabled,
  busy,
  children,
  canSubmit = true,
  onUpload,
}: ContentUploadFormProps) {
  const inputId = useId()
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<File | null>(null)
  const [error, setError] = useState<string | null>(null)

  return (
    <form
      className="space-y-3"
      onSubmit={(event) => {
        event.preventDefault()
        if (!file) return
        const problem = checkArchive(file, limits)
        setError(problem)
        if (problem) return
        if (onUpload(file)) {
          setFile(null)
          if (input.current) input.current.value = ''
        }
      }}
    >
      <div>
        <label
          htmlFor={inputId}
          className="mb-1 block text-sm font-medium text-foreground"
        >
          {label}
        </label>
        <input
          ref={input}
          id={inputId}
          type="file"
          accept=".zip,application/zip"
          disabled={disabled}
          onChange={(event) => {
            const next = event.target.files?.[0] ?? null
            setFile(next)
            setError(next ? checkArchive(next, limits) : null)
          }}
          className="block w-full text-sm text-secondary-foreground file:mr-3 file:rounded-md file:border file:border-border file:bg-secondary file:px-3 file:py-1.5 file:text-sm file:text-foreground disabled:opacity-50"
        />
        <p className="mt-1 text-xs text-muted-foreground">
          {hint ? `${hint} ` : ''}ZIP up to{' '}
          {formatBytes(limits.maxArchiveBytes)}, at most{' '}
          {limits.maxEntryCount.toLocaleString()} entries and{' '}
          {formatBytes(limits.maxTotalUncompressedBytes)} when extracted.
        </p>
        {error && (
          <p className="mt-1 text-xs text-status-error" role="alert">
            {error}
          </p>
        )}
      </div>
      {children}
      <button
        type="submit"
        disabled={disabled || busy || !file || error !== null || !canSubmit}
        className="rounded-md bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-50"
      >
        {busy ? 'Please wait…' : 'Upload and validate'}
      </button>
    </form>
  )
}
