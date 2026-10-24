export interface ReviewCardProps {
  title: string
  children: React.ReactNode
}

export function ReviewCard({ title, children }: ReviewCardProps) {
  return (
    <div className="bg-card border border-border rounded-lg p-5">
      <h3 className="text-xs uppercase tracking-wider text-muted-foreground font-semibold mb-3">
        {title}
      </h3>
      <div className="space-y-2">{children}</div>
    </div>
  )
}
