interface RefreshButtonProps {
  isRefreshing: boolean
  secondsUntilRefresh: number | null
  onRefresh: () => void
}

/** Manual refresh with a countdown to the next automatic refresh. */
export function RefreshButton({
  isRefreshing,
  secondsUntilRefresh,
  onRefresh,
}: RefreshButtonProps) {
  return (
    <button
      type="button"
      onClick={onRefresh}
      disabled={isRefreshing}
      aria-live="polite"
      className="flex items-center gap-2 rounded-md border border-border bg-secondary px-3 py-2.5 text-sm font-medium text-secondary-foreground transition-colors hover:text-foreground disabled:cursor-wait disabled:opacity-80"
    >
      <svg
        className={`h-4 w-4 ${isRefreshing ? 'animate-spin' : ''}`}
        fill="none"
        viewBox="0 0 24 24"
        stroke="currentColor"
        strokeWidth={2}
        aria-hidden="true"
      >
        <path
          strokeLinecap="round"
          strokeLinejoin="round"
          d="M4 4v5h.582m15.356 2A8.001 8.001 0 004.582 9m0 0H9m11 11v-5h-.581m0 0a8.003 8.003 0 01-15.357-2m15.357 2H15"
        />
      </svg>
      {isRefreshing ? (
        'Refreshing...'
      ) : (
        <>
          Refresh
          {secondsUntilRefresh !== null && (
            <span className="font-mono text-xs text-muted-foreground tabular-nums">
              {secondsUntilRefresh}s
            </span>
          )}
        </>
      )}
    </button>
  )
}
