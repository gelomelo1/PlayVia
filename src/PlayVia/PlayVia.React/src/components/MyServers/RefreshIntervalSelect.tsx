import {
  REFRESH_INTERVAL_OPTIONS,
  isRefreshIntervalSeconds,
  type RefreshIntervalSeconds,
} from '../../contexts/preferences-store'

interface RefreshIntervalSelectProps {
  value: RefreshIntervalSeconds
  onChange: (seconds: RefreshIntervalSeconds) => void
}

function label(seconds: number) {
  return seconds < 60 ? `${seconds}s` : `${seconds / 60}m`
}

export function RefreshIntervalSelect({
  value,
  onChange,
}: RefreshIntervalSelectProps) {
  return (
    <label className="flex items-center gap-2 text-xs text-muted-foreground">
      <span className="hidden sm:inline">Auto-refresh</span>
      <select
        value={value}
        onChange={(event) => {
          const seconds = Number(event.target.value)
          if (isRefreshIntervalSeconds(seconds)) onChange(seconds)
        }}
        className="cursor-pointer rounded-md border border-border bg-secondary px-2 py-2.5 text-sm text-foreground"
        aria-label="Automatic refresh interval"
      >
        {REFRESH_INTERVAL_OPTIONS.map((seconds) => (
          <option key={seconds} value={seconds}>
            Every {label(seconds)}
          </option>
        ))}
      </select>
    </label>
  )
}
