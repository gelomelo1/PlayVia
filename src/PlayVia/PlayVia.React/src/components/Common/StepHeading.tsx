export interface StepHeadingProps {
  title: string
  description: string
}

export function StepHeading({ title, description }: StepHeadingProps) {
  return (
    <div className="mb-5">
      <h2 className="font-display font-bold text-2xl text-foreground">
        {title}
      </h2>
      <p className="text-sm text-muted-foreground mt-1">{description}</p>
    </div>
  )
}
