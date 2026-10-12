export function SupportSection({
  id,
  eyebrow,
  title,
  children,
}: {
  id: string
  eyebrow: string
  title: string
  children: React.ReactNode
}) {
  return (
    <section
      id={id}
      className="scroll-mt-20 bg-card border border-border rounded-lg p-5 sm:p-6"
    >
      <p className="text-xs uppercase tracking-[0.18em] text-primary font-semibold mb-1">
        {eyebrow}
      </p>
      <h2 className="font-display font-bold text-2xl text-foreground mb-3">
        {title}
      </h2>
      <div className="text-sm text-secondary-foreground leading-relaxed">
        {children}
      </div>
    </section>
  )
}
