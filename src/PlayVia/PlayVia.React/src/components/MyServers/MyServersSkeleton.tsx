/** Initial-load placeholder for the summary and the server list. */
export function MyServersSkeleton() {
  return (
    <div role="status" aria-label="Loading servers">
      <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 mb-6">
        {Array.from({ length: 4 }, (_, index) => (
          <div
            key={index}
            className="h-[84px] animate-pulse rounded-lg border border-border bg-card"
          />
        ))}
      </div>
      <div className="space-y-3">
        {Array.from({ length: 3 }, (_, index) => (
          <div
            key={index}
            className="h-24 animate-pulse rounded-lg border border-border bg-card"
          />
        ))}
      </div>
    </div>
  )
}
