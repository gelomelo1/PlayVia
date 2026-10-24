export function CreateServerSkeleton() {
  return (
    <div className="mx-auto w-full max-w-screen-xl flex-1 px-4 py-6 sm:px-6">
      <div className="mb-5 h-4 w-48 animate-pulse rounded bg-secondary" />
      <div className="mb-6 space-y-2">
        <div className="h-3 w-32 animate-pulse rounded bg-secondary" />
        <div className="h-9 w-64 animate-pulse rounded bg-secondary" />
        <div className="h-4 w-80 max-w-full animate-pulse rounded bg-secondary" />
      </div>
      <div
        className="mb-7 flex gap-8 rounded-lg border border-border bg-card p-4"
        aria-label="Loading server creation"
        role="status"
      >
        {Array.from({ length: 4 }, (_, index) => (
          <div
            key={index}
            className="h-7 w-28 animate-pulse rounded bg-secondary"
          />
        ))}
      </div>
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        {Array.from({ length: 4 }, (_, index) => (
          <div
            key={index}
            className="h-36 animate-pulse rounded-lg border border-border bg-card"
          />
        ))}
      </div>
    </div>
  )
}
