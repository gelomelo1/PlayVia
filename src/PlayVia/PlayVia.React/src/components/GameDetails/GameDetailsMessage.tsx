export function GameDetailsMessage({
  title,
  message,
  onBack,
  onRetry,
  retrying = false,
}: {
  title: string
  message: string
  onBack: () => void
  onRetry?: () => void
  retrying?: boolean
}) {
  return (
    <main className="flex-1 max-w-screen-xl mx-auto w-full px-4 sm:px-6 py-6">
      <div
        className="rounded-xl border border-border bg-card p-6 sm:p-8"
        role="alert"
      >
        <h1 className="font-display font-bold text-2xl text-foreground">
          {title}
        </h1>
        <p className="mt-2 text-sm text-muted-foreground">{message}</p>
        <div className="mt-5 flex flex-wrap gap-3">
          {onRetry && (
            <button
              type="button"
              onClick={onRetry}
              disabled={retrying}
              className="rounded-md bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-60"
            >
              {retrying ? 'Retrying…' : 'Retry'}
            </button>
          )}
          <button
            type="button"
            onClick={onBack}
            className="rounded-md border border-border bg-secondary px-4 py-2 text-sm font-semibold text-secondary-foreground hover:text-foreground"
          >
            Back to Games
          </button>
        </div>
      </div>
    </main>
  )
}
