export function GameDetailsSkeleton() {
  return (
    <main
      className="flex-1 max-w-screen-xl mx-auto w-full px-4 sm:px-6 py-6"
      aria-busy="true"
      aria-label="Loading game details"
    >
      <div className="mb-5 flex items-center gap-2">
        <div className="h-4 w-12 animate-pulse rounded bg-muted" />
        <div className="h-3 w-3 animate-pulse rounded bg-muted" />
        <div className="h-4 w-28 animate-pulse rounded bg-muted" />
      </div>

      <section className="relative mb-8 min-h-72 overflow-hidden rounded-xl border border-border bg-card">
        <div className="relative flex min-h-72 flex-col items-start gap-5 p-6 sm:flex-row sm:items-end sm:p-8">
          <div className="aspect-[3/4] w-28 animate-pulse rounded-lg bg-muted sm:w-36" />
          <div className="min-w-0 flex-1 space-y-4">
            <div className="flex gap-2">
              <div className="h-5 w-16 animate-pulse rounded bg-muted" />
              <div className="h-5 w-20 animate-pulse rounded bg-muted" />
            </div>
            <div className="h-10 w-3/4 animate-pulse rounded bg-muted" />
            <div className="space-y-2">
              <div className="h-4 w-full animate-pulse rounded bg-muted" />
              <div className="h-4 w-5/6 animate-pulse rounded bg-muted" />
            </div>
            <div className="h-4 w-48 animate-pulse rounded bg-muted" />
          </div>
          <div className="h-10 w-36 animate-pulse rounded-md bg-muted" />
        </div>
      </section>

      <section aria-label="Loading deployment templates">
        <div className="mb-5 flex flex-col gap-2 sm:flex-row sm:items-end sm:justify-between">
          <div className="space-y-2">
            <div className="h-4 w-36 animate-pulse rounded bg-muted" />
            <div className="h-8 w-64 animate-pulse rounded bg-muted" />
            <div className="h-4 w-80 max-w-full animate-pulse rounded bg-muted" />
          </div>
          <div className="h-4 w-20 animate-pulse rounded bg-muted" />
        </div>
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
          {[0, 1].map((item) => (
            <div
              key={item}
              className="min-h-56 animate-pulse rounded-lg border border-border bg-card p-4"
            >
              <div className="mb-4 flex justify-between">
                <div className="space-y-2">
                  <div className="h-5 w-40 rounded bg-muted" />
                  <div className="h-6 w-52 rounded bg-muted" />
                  <div className="h-3 w-28 rounded bg-muted" />
                </div>
                <div className="h-5 w-5 rounded bg-muted" />
              </div>
              <div className="space-y-2">
                <div className="h-4 w-full rounded bg-muted" />
                <div className="h-4 w-4/5 rounded bg-muted" />
              </div>
              <div className="mt-6 flex justify-between border-t border-border/70 pt-4">
                <div className="h-4 w-28 rounded bg-muted" />
                <div className="h-8 w-40 rounded bg-muted" />
              </div>
            </div>
          ))}
        </div>
      </section>
    </main>
  )
}
