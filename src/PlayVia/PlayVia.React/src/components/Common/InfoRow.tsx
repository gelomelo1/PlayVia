export function InfoRow({
  label,
  value,
  mono,
}: {
  label: string
  value: React.ReactNode
  mono?: boolean
}) {
  return (
    <div className="flex justify-between items-center py-1.5 border-b border-border/40 last:border-0 gap-4">
      <span className="text-sm text-muted-foreground flex-shrink-0">
        {label}
      </span>
      <span
        className={`text-sm text-foreground font-medium text-right ${mono ? 'font-mono' : ''}`}
      >
        {value}
      </span>
    </div>
  )
}
