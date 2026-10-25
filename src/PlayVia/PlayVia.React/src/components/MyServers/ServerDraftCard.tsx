import { useState } from 'react'
import type { ServerDraftDto } from '../../api/generated/models'
import HostingModeBadge from '../Common/HostingModeBadge'
import { formatDateTime } from '../../utils/format'

export type DraftAction = 'resume' | 'launch' | 'delete'

interface ServerDraftCardProps {
  draft: ServerDraftDto
  pendingAction?: DraftAction
  onAction: (draft: ServerDraftDto, action: DraftAction) => void
}

export function ServerDraftCard({
  draft,
  pendingAction,
  onAction,
}: ServerDraftCardProps) {
  const [confirmingDelete, setConfirmingDelete] = useState(false)
  const busy = pendingAction !== undefined

  return (
    <div className="group flex flex-col sm:flex-row bg-card border border-dashed border-border rounded-lg overflow-hidden hover:border-primary/40 transition-all">
      <div className="relative w-full sm:w-28 h-24 sm:h-auto flex-shrink-0 overflow-hidden bg-secondary">
        {draft.game.coverImage ? (
          <img
            src={draft.game.coverImage}
            alt={draft.game.name}
            className="w-full h-full object-cover opacity-70"
            loading="lazy"
          />
        ) : (
          <div
            className="w-full h-full"
            role="img"
            aria-label="Cover art unavailable"
          />
        )}
      </div>

      <div className="flex flex-1 flex-col sm:flex-row items-start sm:items-center px-4 py-3 gap-3 min-w-0">
        <div className="flex-1 min-w-0">
          <h3 className="font-display font-bold text-base text-foreground truncate">
            {draft.name}
          </h3>
          <p className="text-xs text-muted-foreground mt-0.5 truncate">
            {draft.game.name || 'Game metadata unavailable'} ·{' '}
            {draft.definition.name} · v{draft.definition.version}
          </p>
          <div className="flex flex-wrap items-center gap-2 mt-2">
            <span className="text-xs font-medium text-muted-foreground">
              Draft
            </span>
            <HostingModeBadge hostingMode={draft.hostingMode} size="sm" />
            <span className="text-xs text-muted-foreground">
              Saved {formatDateTime(draft.updatedAt)}
            </span>
          </div>
          {!draft.isLaunchable && draft.launchBlockedReason && (
            <p className="mt-2 text-xs text-status-error">
              {draft.launchBlockedReason}
            </p>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-2 flex-shrink-0">
          {confirmingDelete ? (
            <>
              <span className="text-xs text-muted-foreground">
                Delete this draft?
              </span>
              <button
                type="button"
                onClick={() => {
                  setConfirmingDelete(false)
                  onAction(draft, 'delete')
                }}
                className="px-3 py-1.5 rounded-md bg-red-500/10 border border-red-500/30 text-red-400 text-xs font-semibold hover:bg-red-500/20"
              >
                Delete
              </button>
              <button
                type="button"
                onClick={() => setConfirmingDelete(false)}
                className="px-3 py-1.5 rounded-md border border-border bg-secondary text-xs font-medium text-secondary-foreground hover:text-foreground"
              >
                Cancel
              </button>
            </>
          ) : (
            <>
              <button
                type="button"
                disabled={busy}
                onClick={() => onAction(draft, 'resume')}
                className="px-3 py-1.5 rounded-md border border-border bg-secondary text-xs font-semibold text-secondary-foreground hover:text-foreground disabled:opacity-50"
              >
                Resume editing
              </button>
              <button
                type="button"
                disabled={busy || !draft.isLaunchable}
                onClick={() => onAction(draft, 'launch')}
                title={
                  draft.isLaunchable
                    ? 'Create a server from this draft'
                    : (draft.launchBlockedReason ?? undefined)
                }
                className="px-3 py-1.5 rounded-md bg-primary text-primary-foreground text-xs font-semibold hover:bg-primary/90 disabled:cursor-not-allowed disabled:opacity-50"
              >
                {pendingAction === 'launch' ? 'Launching…' : 'Launch'}
              </button>
              <button
                type="button"
                disabled={busy}
                onClick={() => setConfirmingDelete(true)}
                className="p-1.5 rounded-md text-muted-foreground hover:text-red-400 hover:bg-secondary disabled:opacity-50"
                title="Delete draft"
                aria-label={`Delete draft ${draft.name}`}
              >
                <svg
                  className="w-4 h-4"
                  fill="none"
                  viewBox="0 0 24 24"
                  stroke="currentColor"
                  strokeWidth={2}
                >
                  <path
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    d="M19 7l-.867 12.142A2 2 0 0116.138 21H7.862a2 2 0 01-1.995-1.858L5 7m5 4v6m4-6v6m1-10V4a1 1 0 00-1-1h-4a1 1 0 00-1 1v3M4 7h16"
                  />
                </svg>
              </button>
            </>
          )}
        </div>
      </div>
    </div>
  )
}
