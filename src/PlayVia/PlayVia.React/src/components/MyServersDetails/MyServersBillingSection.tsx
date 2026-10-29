import type { ServerHostingDto } from '../../api/generated/models'
import { HOSTING_MODE_LABELS } from '../../constants/hosting-modes'
import { InfoCard } from '../Common/InfoCard'
import { InfoRow } from '../Common/InfoRow'

/** Billing as reported by the backend; no amount is ever invented. */
export function MyServersBillingSection({
  hosting,
}: {
  hosting: ServerHostingDto
}) {
  const { billing } = hosting
  return (
    <div className="space-y-4">
      <InfoCard title="Billing">
        <InfoRow
          label="Hosting mode"
          value={HOSTING_MODE_LABELS[hosting.hostingMode]}
        />
        <InfoRow label="Provider" value={hosting.provider} />
        <InfoRow
          label="Monthly cost"
          value={
            billing.available && billing.monthlyCost !== null ? (
              `${billing.monthlyCost.toFixed(2)} ${billing.currency ?? ''}`.trim()
            ) : (
              <span className="font-normal text-muted-foreground">
                Not available
              </span>
            )
          }
        />
      </InfoCard>
      {!billing.available && (
        <div
          className="rounded-lg border border-border bg-card p-6 text-center"
          role="note"
        >
          <h3 className="font-display text-lg font-semibold text-foreground">
            Billing is not available for this server
          </h3>
          <p className="mt-1 text-sm text-muted-foreground">
            {billing.message}
          </p>
        </div>
      )}
    </div>
  )
}
