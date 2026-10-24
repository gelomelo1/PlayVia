export interface ReviewRowProps {
  label: string
  value: string
  mono?: boolean
}

export function ReviewRow({ label, value, mono }: ReviewRowProps) {
  return (
    <div className="flex justify-between gap-4 text-sm">
      <span className="text-muted-foreground">{label}</span>
      <span
        className={`text-foreground font-medium text-right ${mono ? 'font-mono' : ''}`}
      >
        {value}
      </span>
    </div>
  )
}
