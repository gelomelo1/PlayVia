import { useEffect, useId, useRef, type ReactNode } from 'react'

interface DialogProps {
  open: boolean
  title: string
  children: ReactNode
  actions: ReactNode
  onClose: () => void
  tone?: 'default' | 'danger'
  /** Wide dialogs hold editors. */
  size?: 'default' | 'wide'
}

/** Accessible modal built on the native dialog element (focus trap, Esc). */
export function Dialog({
  open,
  title,
  children,
  actions,
  onClose,
  tone = 'default',
  size = 'default',
}: DialogProps) {
  const ref = useRef<HTMLDialogElement>(null)
  const titleId = useId()

  useEffect(() => {
    const dialog = ref.current
    if (!dialog) return
    if (open && !dialog.open) {
      if (typeof dialog.showModal === 'function') dialog.showModal()
      else dialog.setAttribute('open', '')
    } else if (!open && dialog.open) {
      if (typeof dialog.close === 'function') dialog.close()
      else dialog.removeAttribute('open')
    }
  }, [open])

  if (!open) return null

  return (
    <dialog
      ref={ref}
      aria-labelledby={titleId}
      onCancel={(event) => {
        event.preventDefault()
        onClose()
      }}
      className={`m-auto w-[calc(100%-2rem)] ${size === 'wide' ? 'max-w-4xl' : 'max-w-lg'} rounded-xl border border-border bg-card p-0 text-foreground shadow-2xl backdrop:bg-black/70`}
    >
      <div className="p-5">
        <h2
          id={titleId}
          className={`font-display text-lg font-bold ${tone === 'danger' ? 'text-status-error' : 'text-foreground'}`}
        >
          {title}
        </h2>
        <div className="mt-3 space-y-3 text-sm text-secondary-foreground">
          {children}
        </div>
        <div className="mt-5 flex flex-wrap justify-end gap-2">{actions}</div>
      </div>
    </dialog>
  )
}
