import type {
  FeatureAvailability,
  ServerFeatureDto,
} from '../../api/generated/models'

const LABELS: Record<FeatureAvailability, string> = {
  available: 'Available',
  unsupported: 'Not supported',
  unavailable: 'Unavailable right now',
  unknown: 'Not verified',
  comingSoon: 'Coming soon',
}

const STYLES: Record<FeatureAvailability, string> = {
  available:
    'text-status-running border-status-running/30 bg-status-running/10',
  unsupported: 'text-muted-foreground border-border bg-secondary',
  unavailable:
    'text-status-starting border-status-starting/30 bg-status-starting/10',
  unknown: 'text-muted-foreground border-border bg-secondary',
  comingSoon:
    'text-status-deploying border-status-deploying/30 bg-status-deploying/10',
}

export function FeatureBadge({ feature }: { feature: ServerFeatureDto }) {
  return (
    <span
      className={`inline-flex rounded border px-1.5 py-0.5 text-[11px] font-medium ${STYLES[feature.availability]}`}
    >
      {LABELS[feature.availability]}
    </span>
  )
}

/** Explains why a feature's controls are disabled; renders nothing when usable. */
export function FeatureNotice({
  feature,
}: {
  feature: ServerFeatureDto | undefined
}) {
  if (!feature || feature.availability === 'available') return null
  return (
    <div
      className="flex flex-wrap items-start gap-2 rounded-md border border-border bg-secondary/40 p-3 text-sm"
      role="note"
    >
      <FeatureBadge feature={feature} />
      <p className="min-w-0 flex-1 text-secondary-foreground">
        <span className="font-medium text-foreground">{feature.name}:</span>{' '}
        {feature.reason ?? 'This feature is not available for this server.'}
      </p>
    </div>
  )
}
