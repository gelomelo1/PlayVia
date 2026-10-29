import { useEffect, useMemo, useRef, useState } from 'react'
import type { MetricPointDto } from '../../api/generated/models'

interface MetricHistoryChartProps {
  points: MetricPointDto[]
  from: string
  to: string
  /** Expected seconds between samples; longer silences are drawn as gaps. */
  sampleIntervalSeconds: number
  unit: string
  label: string
  /** Formats axis and tooltip values; defaults to the number and its unit. */
  formatValue?: (value: number) => string
}

const HEIGHT = 220
const MARGIN = { top: 12, right: 16, bottom: 28, left: 64 }

function niceMax(value: number) {
  if (value <= 4) return 4
  const magnitude = 10 ** Math.floor(Math.log10(value))
  const step = [1, 2, 2.5, 5, 10].find(
    (candidate) => value <= candidate * magnitude * 4,
  )!
  return Math.ceil(value / (step * magnitude)) * step * magnitude
}

function formatTime(ms: number, spanMs: number) {
  const date = new Date(ms)
  return spanMs > 36 * 3_600_000
    ? date.toLocaleString(undefined, {
        weekday: 'short',
        hour: '2-digit',
        minute: '2-digit',
      })
    : date.toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' })
}

/**
 * Single-series time chart of recorded observations of one metric (one
 * measure per chart, one y-axis). Missing samples stay visible as gaps rather
 * than being bridged by a line.
 */
export function MetricHistoryChart({
  points,
  from,
  to,
  sampleIntervalSeconds,
  unit,
  label,
  formatValue,
}: MetricHistoryChartProps) {
  const container = useRef<HTMLDivElement>(null)
  const [width, setWidth] = useState(640)
  const [hover, setHover] = useState<number | null>(null)

  useEffect(() => {
    const element = container.current
    if (!element || typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(([entry]) =>
      setWidth(Math.max(280, Math.round(entry.contentRect.width))),
    )
    observer.observe(element)
    return () => observer.disconnect()
  }, [])

  const start = new Date(from).getTime()
  const end = new Date(to).getTime()
  const span = Math.max(1, end - start)
  const data = useMemo(
    () =>
      points.map((point) => ({
        t: new Date(point.observedAt).getTime(),
        v: point.value,
      })),
    [points],
  )
  const yMax = niceMax(Math.max(0, ...data.map((point) => point.v)))
  const plotWidth = width - MARGIN.left - MARGIN.right
  const plotHeight = HEIGHT - MARGIN.top - MARGIN.bottom
  const x = (t: number) => MARGIN.left + ((t - start) / span) * plotWidth
  const y = (v: number) => MARGIN.top + plotHeight - (v / yMax) * plotHeight

  // Consecutive samples further apart than 2.5 intervals start a new segment.
  const segments = useMemo(() => {
    const gap = sampleIntervalSeconds * 2500
    const result: { t: number; v: number }[][] = []
    for (const point of data) {
      const last = result.at(-1)?.at(-1)
      if (!last || point.t - last.t > gap) result.push([point])
      else result.at(-1)!.push(point)
    }
    return result
  }, [data, sampleIntervalSeconds])

  const yTicks = [0, 0.25, 0.5, 0.75, 1].map((fraction) => fraction * yMax)
  const xTicks = Array.from(
    { length: 5 },
    (_, index) => start + (span * index) / 4,
  )
  const active = hover === null ? null : data[hover]

  const onMove = (event: React.PointerEvent<SVGRectElement>) => {
    if (data.length === 0) return
    const bounds = event.currentTarget.getBoundingClientRect()
    const t = start + ((event.clientX - bounds.left) / bounds.width) * span
    let nearest = 0
    data.forEach((point, index) => {
      if (Math.abs(point.t - t) < Math.abs(data[nearest].t - t)) nearest = index
    })
    setHover(nearest)
  }

  return (
    <div ref={container} className="relative w-full">
      <svg
        width={width}
        height={HEIGHT}
        role="img"
        aria-label={`${label} from ${new Date(from).toLocaleString()} to ${new Date(to).toLocaleString()}, ${data.length} observations`}
        className="block"
      >
        {yTicks.map((tick) => (
          <g key={tick}>
            <line
              x1={MARGIN.left}
              x2={width - MARGIN.right}
              y1={y(tick)}
              y2={y(tick)}
              className="stroke-border"
              strokeWidth={1}
            />
            <text
              x={MARGIN.left - 8}
              y={y(tick)}
              dy="0.32em"
              textAnchor="end"
              className="fill-muted-foreground text-[11px]"
            >
              {formatValue
                ? formatValue(tick)
                : Number.isInteger(tick)
                  ? tick
                  : tick.toFixed(1)}
            </text>
          </g>
        ))}
        {xTicks.map((tick, index) => (
          <text
            key={tick}
            x={x(tick)}
            y={HEIGHT - 8}
            textAnchor={
              index === 0
                ? 'start'
                : index === xTicks.length - 1
                  ? 'end'
                  : 'middle'
            }
            className="fill-muted-foreground text-[11px]"
          >
            {formatTime(tick, span)}
          </text>
        ))}
        {segments.map((segment) =>
          segment.length === 1 ? (
            <circle
              key={segment[0].t}
              cx={x(segment[0].t)}
              cy={y(segment[0].v)}
              r={3}
              className="fill-primary"
            />
          ) : (
            <polyline
              key={segment[0].t}
              points={segment
                .map((point) => `${x(point.t)},${y(point.v)}`)
                .join(' ')}
              fill="none"
              className="stroke-primary"
              strokeWidth={2}
              strokeLinejoin="round"
              strokeLinecap="round"
            />
          ),
        )}
        {active && (
          <g pointerEvents="none">
            <line
              x1={x(active.t)}
              x2={x(active.t)}
              y1={MARGIN.top}
              y2={MARGIN.top + plotHeight}
              className="stroke-muted-foreground"
              strokeWidth={1}
            />
            <circle
              cx={x(active.t)}
              cy={y(active.v)}
              r={5}
              className="fill-primary stroke-card"
              strokeWidth={2}
            />
          </g>
        )}
        <rect
          x={MARGIN.left}
          y={MARGIN.top}
          width={Math.max(0, plotWidth)}
          height={plotHeight}
          fill="transparent"
          onPointerMove={onMove}
          onPointerLeave={() => setHover(null)}
        />
      </svg>
      {active && (
        <div
          className="pointer-events-none absolute z-10 rounded-md border border-border bg-panel px-2.5 py-1.5 text-xs shadow-lg"
          style={{
            left: Math.min(Math.max(x(active.t) + 10, 0), width - 150),
            top: MARGIN.top,
          }}
          role="status"
        >
          <p className="text-muted-foreground">
            {new Date(active.t).toLocaleString()}
          </p>
          <p className="font-medium text-foreground">
            {formatValue
              ? formatValue(active.v)
              : `${Number.isInteger(active.v) ? active.v : active.v.toFixed(2)} ${unit}`}
          </p>
        </div>
      )}
    </div>
  )
}
