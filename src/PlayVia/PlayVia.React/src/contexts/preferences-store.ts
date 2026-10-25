import { create } from 'zustand'
import { createJSONStorage, persist } from 'zustand/middleware'

export const REFRESH_INTERVAL_OPTIONS = [15, 30, 60, 120] as const
export const DEFAULT_REFRESH_INTERVAL_SECONDS = 30

export type RefreshIntervalSeconds = (typeof REFRESH_INTERVAL_OPTIONS)[number]

interface PreferencesState {
  serverRefreshIntervalSeconds: RefreshIntervalSeconds
  setServerRefreshIntervalSeconds: (seconds: RefreshIntervalSeconds) => void
}

export function isRefreshIntervalSeconds(
  value: unknown,
): value is RefreshIntervalSeconds {
  return REFRESH_INTERVAL_OPTIONS.some((option) => option === value)
}

/** Browser-local user preferences, persisted in localStorage. */
export const usePreferencesStore = create<PreferencesState>()(
  persist(
    (set) => ({
      serverRefreshIntervalSeconds: DEFAULT_REFRESH_INTERVAL_SECONDS,
      setServerRefreshIntervalSeconds: (seconds) =>
        set({ serverRefreshIntervalSeconds: seconds }),
    }),
    {
      name: 'playvia.preferences',
      storage: createJSONStorage(() => localStorage),
      version: 1,
      merge: (persisted, current) => {
        const stored = persisted as Partial<PreferencesState> | undefined
        return {
          ...current,
          serverRefreshIntervalSeconds: isRefreshIntervalSeconds(
            stored?.serverRefreshIntervalSeconds,
          )
            ? stored.serverRefreshIntervalSeconds
            : DEFAULT_REFRESH_INTERVAL_SECONDS,
        }
      },
    },
  ),
)
