/** Billing is not implemented; this section states so rather than inventing costs. */
export function MyServersBillingSection() {
  return (
    <div className="rounded-lg border border-border bg-card p-6 text-center">
      <h3 className="font-display text-lg font-semibold text-foreground">
        Billing is not available yet
      </h3>
      <p className="mt-1 text-sm text-muted-foreground">
        PlayVia does not charge for servers yet, so there are no costs to show.
      </p>
    </div>
  )
}
