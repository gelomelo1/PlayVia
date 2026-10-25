import { useCallback, useEffect, useRef, useState } from 'react'

export interface PollingRefreshOptions {
  /** Time between the end of one refresh and the start of the next one. */
  intervalMs: number
  /** Performs one refresh. It should settle (resolve or reject) once done. */
  refresh: () => Promise<unknown>
  /** When false, nothing is scheduled (for example before the first load). */
  enabled?: boolean
  /**
   * When the data last changed for any reason (for example a query's
   * dataUpdatedAt). A newer value restarts the countdown.
   */
  lastUpdatedAt?: number
  /** Skip automatic refreshes while the browser tab is hidden. */
  pauseWhenHidden?: boolean
}

export interface PollingRefreshState {
  /** Whole seconds until the next automatic refresh; null when not scheduled. */
  secondsUntilRefresh: number | null
  /** True while a refresh started by this hook is in flight. */
  isRefreshing: boolean
  /** Refreshes immediately and restarts the countdown afterwards. */
  refreshNow: () => void
}

const TICK_MS = 1000

/** Milliseconds until the next refresh, given when the last one settled. */
export function getMillisecondsUntilRefresh(
  anchorAt: number,
  intervalMs: number,
  now: number,
) {
  return Math.max(0, anchorAt + intervalMs - now)
}

function isDocumentHidden() {
  return (
    typeof document !== 'undefined' && document.visibilityState === 'hidden'
  )
}

/**
 * Reusable REST polling: schedules refreshes from timestamps (never from an
 * assumed request duration), never overlaps two refreshes, pauses while the
 * tab is hidden, and cleans up its timers on unmount or interval changes.
 */
export function usePollingRefresh({
  intervalMs,
  refresh,
  enabled = true,
  lastUpdatedAt,
  pauseWhenHidden = true,
}: PollingRefreshOptions): PollingRefreshState {
  const [now, setNow] = useState(() => Date.now())
  const [settledAt, setSettledAt] = useState(() => Date.now())
  const [isRefreshing, setIsRefreshing] = useState(false)
  const [hidden, setHidden] = useState(isDocumentHidden)
  const inFlight = useRef(false)
  const mounted = useRef(true)
  const refreshRef = useRef(refresh)

  useEffect(() => {
    refreshRef.current = refresh
  }, [refresh])

  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
    }
  }, [])

  const run = useCallback(() => {
    if (inFlight.current) return
    inFlight.current = true
    setIsRefreshing(true)
    void refreshRef
      .current()
      .catch(() => {
        // Failures are reported by the data source; the schedule continues.
      })
      .finally(() => {
        inFlight.current = false
        if (!mounted.current) return
        const finishedAt = Date.now()
        setIsRefreshing(false)
        setSettledAt(finishedAt)
        setNow(finishedAt)
      })
  }, [])

  const anchorAt = Math.max(settledAt, lastUpdatedAt ?? 0)
  const remaining = getMillisecondsUntilRefresh(anchorAt, intervalMs, now)

  useEffect(() => {
    if (!enabled) return
    const timer = window.setInterval(() => setNow(Date.now()), TICK_MS)
    return () => window.clearInterval(timer)
  }, [enabled])

  useEffect(() => {
    if (!enabled || remaining > 0 || inFlight.current) return
    if (pauseWhenHidden && hidden) return
    run()
  }, [enabled, hidden, pauseWhenHidden, remaining, run])

  useEffect(() => {
    if (!enabled || !pauseWhenHidden) return
    // Overdue data is refreshed as soon as the tab becomes visible again.
    const onVisibilityChange = () => {
      setHidden(isDocumentHidden())
      setNow(Date.now())
    }
    onVisibilityChange()
    document.addEventListener('visibilitychange', onVisibilityChange)
    return () =>
      document.removeEventListener('visibilitychange', onVisibilityChange)
  }, [enabled, pauseWhenHidden])

  return {
    secondsUntilRefresh: enabled ? Math.ceil(remaining / 1000) : null,
    isRefreshing,
    refreshNow: run,
  }
}
