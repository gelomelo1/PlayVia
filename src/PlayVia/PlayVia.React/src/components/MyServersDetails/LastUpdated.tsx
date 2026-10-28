import { useEffect, useState } from 'react'

/** "Updated 12s ago" for the last successful refresh of the page data. */
export function LastUpdated({ at }: { at: number }) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000)
    return () => window.clearInterval(timer)
  }, [])
  if (!at) return null
  const seconds = Math.max(0, Math.round((now - at) / 1000))
  return (
    <span className="text-xs text-muted-foreground" aria-live="off">
      Updated {seconds < 60 ? `${seconds}s` : `${Math.floor(seconds / 60)}m`}{' '}
      ago
    </span>
  )
}
