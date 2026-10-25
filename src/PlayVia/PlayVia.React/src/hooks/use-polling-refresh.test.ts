import { act, cleanup, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { usePollingRefresh } from './use-polling-refresh'

function deferred() {
  let resolve!: () => void
  let reject!: (error: unknown) => void
  const promise = new Promise<void>((onResolve, onReject) => {
    resolve = onResolve
    reject = onReject
  })
  return { promise, resolve, reject }
}

async function advance(milliseconds: number) {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(milliseconds)
  })
}

describe('usePollingRefresh', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-10-25T12:00:00Z'))
  })

  afterEach(() => {
    cleanup()
    vi.useRealTimers()
  })

  it('counts down from the interval and refreshes when it elapses', async () => {
    const refresh = vi.fn(() => Promise.resolve())
    const { result } = renderHook(() =>
      usePollingRefresh({ intervalMs: 30_000, refresh }),
    )

    expect(result.current.secondsUntilRefresh).toBe(30)
    await advance(10_000)
    expect(result.current.secondsUntilRefresh).toBe(20)
    expect(refresh).not.toHaveBeenCalled()

    await advance(20_000)
    expect(refresh).toHaveBeenCalledTimes(1)
    expect(result.current.secondsUntilRefresh).toBe(30)
  })

  it('restarts the countdown from when a manual refresh finishes', async () => {
    const pending = deferred()
    const refresh = vi.fn(() => pending.promise)
    const { result } = renderHook(() =>
      usePollingRefresh({ intervalMs: 30_000, refresh }),
    )
    await advance(20_000)

    act(() => result.current.refreshNow())
    expect(result.current.isRefreshing).toBe(true)

    // A slow request does not eat into the next interval.
    await advance(5_000)
    await act(async () => pending.resolve())
    expect(result.current.isRefreshing).toBe(false)
    expect(result.current.secondsUntilRefresh).toBe(30)
  })

  it('never runs two refreshes at the same time', async () => {
    const pending = deferred()
    const refresh = vi.fn(() => pending.promise)
    const { result } = renderHook(() =>
      usePollingRefresh({ intervalMs: 1_000, refresh }),
    )

    act(() => result.current.refreshNow())
    act(() => result.current.refreshNow())
    await advance(5_000)
    expect(refresh).toHaveBeenCalledTimes(1)

    await act(async () => pending.resolve())
    expect(result.current.isRefreshing).toBe(false)
  })

  it('keeps polling after a failed refresh', async () => {
    const refresh = vi
      .fn<() => Promise<void>>()
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValue(undefined)
    renderHook(() => usePollingRefresh({ intervalMs: 10_000, refresh }))

    await advance(10_000)
    await advance(10_000)
    expect(refresh).toHaveBeenCalledTimes(2)
  })

  it('restarts the countdown when the data was updated elsewhere', async () => {
    const refresh = vi.fn(() => Promise.resolve())
    const { result, rerender } = renderHook(
      ({ updatedAt }) =>
        usePollingRefresh({
          intervalMs: 30_000,
          refresh,
          lastUpdatedAt: updatedAt,
        }),
      { initialProps: { updatedAt: Date.now() } },
    )
    await advance(25_000)

    rerender({ updatedAt: Date.now() })
    await advance(1_000)
    expect(result.current.secondsUntilRefresh).toBe(29)
    expect(refresh).not.toHaveBeenCalled()
  })

  it('does nothing while disabled or hidden, and stops on unmount', async () => {
    const refresh = vi.fn(() => Promise.resolve())
    const { result, rerender, unmount } = renderHook(
      ({ enabled }) =>
        usePollingRefresh({ intervalMs: 5_000, refresh, enabled }),
      { initialProps: { enabled: false } },
    )
    await advance(20_000)
    expect(result.current.secondsUntilRefresh).toBeNull()
    expect(refresh).not.toHaveBeenCalled()

    const visibility = vi
      .spyOn(document, 'visibilityState', 'get')
      .mockReturnValue('hidden')
    rerender({ enabled: true })
    await advance(20_000)
    expect(refresh).not.toHaveBeenCalled()

    // Becoming visible again refreshes the overdue data at once.
    visibility.mockReturnValue('visible')
    await act(async () => {
      document.dispatchEvent(new Event('visibilitychange'))
    })
    expect(refresh).toHaveBeenCalledTimes(1)

    unmount()
    await advance(60_000)
    expect(refresh).toHaveBeenCalledTimes(1)
  })
})
