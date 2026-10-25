import type { ServerDraftDto } from '../../api/generated/models'
import { ServerDraftCard, type DraftAction } from './ServerDraftCard'

interface MyServersDraftListSectionProps {
  drafts: ServerDraftDto[] | undefined
  isLoading: boolean
  isError: boolean
  isRetrying: boolean
  onRetry: () => void
  pendingActions: Record<string, DraftAction | undefined>
  onAction: (draft: ServerDraftDto, action: DraftAction) => void
}

export function MyServersDraftListSection({
  drafts,
  isLoading,
  isError,
  isRetrying,
  onRetry,
  pendingActions,
  onAction,
}: MyServersDraftListSectionProps) {
  if (isLoading) {
    return (
      <div className="space-y-3" role="status" aria-label="Loading drafts">
        {Array.from({ length: 2 }, (_, index) => (
          <div
            key={index}
            className="h-24 animate-pulse rounded-lg border border-border bg-card"
          />
        ))}
      </div>
    )
  }

  if (isError && !drafts) {
    return (
      <div
        className="rounded-lg border border-border bg-card px-5 py-10 text-center"
        role="alert"
      >
        <p className="text-sm text-muted-foreground">
          Your drafts could not be loaded.
        </p>
        <button
          type="button"
          onClick={onRetry}
          disabled={isRetrying}
          className="mt-3 rounded-md bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-60"
        >
          {isRetrying ? 'Retrying…' : 'Retry'}
        </button>
      </div>
    )
  }

  if (!drafts || drafts.length === 0) {
    return (
      <div className="flex flex-col items-center justify-center py-24 text-center">
        <h3 className="font-display font-semibold text-lg text-foreground mb-1">
          No drafts
        </h3>
        <p className="text-muted-foreground text-sm">
          Save a draft from the Create Server wizard to finish it later.
        </p>
      </div>
    )
  }

  return (
    <div className="space-y-3">
      {drafts.map((draft) => (
        <ServerDraftCard
          key={draft.id}
          draft={draft}
          pendingAction={pendingActions[draft.id]}
          onAction={onAction}
        />
      ))}
    </div>
  )
}
