export function ServerDefinitionDetailsSkeleton() {
  return (
    <main
      className="flex-1 max-w-screen-xl mx-auto w-full px-4 sm:px-6 py-6"
      aria-busy="true"
      aria-label="Loading server definition"
    >
      <div className="mb-5 flex items-center gap-2">
        <div className="h-4 w-12 animate-pulse rounded bg-muted" />
        <div className="h-3 w-3 animate-pulse rounded bg-muted" />
        <div className="h-4 w-28 animate-pulse rounded bg-muted" />
        <div className="h-3 w-3 animate-pulse rounded bg-muted" />
        <div className="h-4 w-36 animate-pulse rounded bg-muted" />
      </div>

      <section className="relative mb-6 min-h-64 overflow-hidden rounded-xl border border-border bg-card">
        <div className="p-6 sm:p-8">
          <div className="mb-4 flex gap-2">
            <div className="h-5 w-24 animate-pulse rounded bg-muted" />
            <div className="h-5 w-20 animate-pulse rounded bg-muted" />
            <div className="h-5 w-16 animate-pulse rounded bg-muted" />
          </div>
          <div className="flex flex-col gap-5 lg:flex-row lg:items-end">
            <div className="flex-1 space-y-3">
              <div className="h-4 w-28 animate-pulse rounded bg-muted" />
              <div className="h-10 w-3/4 animate-pulse rounded bg-muted" />
              <div className="h-4 w-48 animate-pulse rounded bg-muted" />
              <div className="space-y-2 pt-2">
                <div className="h-4 w-full animate-pulse rounded bg-muted" />
                <div className="h-4 w-5/6 animate-pulse rounded bg-muted" />
              </div>
            </div>
            <div className="h-10 w-36 animate-pulse rounded-md bg-muted" />
          </div>
        </div>
      </section>

      <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[1fr_20rem]">
        <section aria-label="Loading server definition versions">
          <div className="mb-4 space-y-2">
            <div className="h-4 w-32 animate-pulse rounded bg-muted" />
            <div className="h-8 w-52 animate-pulse rounded bg-muted" />
          </div>
          <div className="space-y-3">
            {[0, 1].map((item) => (
              <div
                key={item}
                className="h-72 animate-pulse rounded-lg border border-border bg-card p-4"
              >
                <div className="h-6 w-36 rounded bg-muted" />
                <div className="mt-3 flex gap-2">
                  <div className="h-5 w-16 rounded bg-muted" />
                  <div className="h-5 w-20 rounded bg-muted" />
                  <div className="h-5 w-12 rounded bg-muted" />
                </div>
                <div className="mt-6 space-y-2">
                  <div className="h-4 w-full rounded bg-muted" />
                  <div className="h-4 w-4/5 rounded bg-muted" />
                </div>
                <div className="mt-12 flex justify-between border-t border-border pt-3">
                  <div className="h-5 w-24 rounded bg-muted" />
                  <div className="h-8 w-40 rounded bg-muted" />
                </div>
              </div>
            ))}
          </div>
        </section>

        <aside
          aria-label="Loading deployment guidance"
          className="rounded-lg border border-border bg-card p-5"
        >
          <div className="h-6 w-40 animate-pulse rounded bg-muted" />
          <div className="mt-2 h-4 w-full animate-pulse rounded bg-muted" />
          <div className="mt-5 grid grid-cols-2 gap-2">
            <div className="h-24 animate-pulse rounded-md bg-muted" />
            <div className="h-24 animate-pulse rounded-md bg-muted" />
          </div>
          <div className="mt-5 h-24 animate-pulse rounded-md bg-muted" />
          <div className="mt-5 space-y-4">
            {[0, 1, 2].map((item) => (
              <div key={item} className="space-y-2">
                <div className="h-4 w-40 animate-pulse rounded bg-muted" />
                <div className="h-3 w-full animate-pulse rounded bg-muted" />
              </div>
            ))}
          </div>
        </aside>
      </div>
    </main>
  )
}
