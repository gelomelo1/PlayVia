/** Initial-load placeholder of the server details page. */
export function MyServersDetailsSkeleton() {
  return (
    <div
      className="mx-auto w-full max-w-screen-xl flex-1 px-4 py-6 sm:px-6"
      role="status"
      aria-label="Loading server"
    >
      <div className="mb-5 h-4 w-28 animate-pulse rounded bg-card" />
      <div className="mb-5 h-36 animate-pulse rounded-xl border border-border bg-card sm:h-44" />
      <div className="mb-5 flex gap-2">
        {Array.from({ length: 5 }, (_, index) => (
          <div key={index} className="h-8 w-24 animate-pulse rounded bg-card" />
        ))}
      </div>
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
        {Array.from({ length: 6 }, (_, index) => (
          <div
            key={index}
            className="h-32 animate-pulse rounded-lg border border-border bg-card"
          />
        ))}
      </div>
    </div>
  )
}
