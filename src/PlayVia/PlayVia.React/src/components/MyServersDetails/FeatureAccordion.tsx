import { useId, useState } from 'react'
import type {
  FeatureVersionSupport,
  ServerFeatureDto,
} from '../../api/generated/models'
import { FeatureBadge } from './FeatureNotice'

const VERSION_SUPPORT: Record<FeatureVersionSupport, string> = {
  verified: 'Declared and verified',
  unsupported: 'Declared, verification failed',
  notDeclared: 'Not declared',
  notVerified: 'Not verified (no adapter declared)',
}

/** Why a feature cannot be used, with the registry, code and version facts. */
export function FeatureUnavailableExplanation({
  feature,
}: {
  feature: ServerFeatureDto
}) {
  return (
    <div className="space-y-2 text-sm" role="note">
      <p className="text-secondary-foreground">
        <span className="font-medium text-foreground">
          {feature.availability === 'unavailable'
            ? 'Unavailable right now: '
            : 'Not supported for this server: '}
        </span>
        {feature.reason ?? 'This feature is not available for this server.'}
      </p>
      <dl className="grid grid-cols-1 gap-x-4 gap-y-1 text-xs text-muted-foreground sm:grid-cols-3">
        <div>
          <dt className="inline">Adapter registry: </dt>
          <dd className="inline text-secondary-foreground">Registered</dd>
        </div>
        <div>
          <dt className="inline">Adapter implementation: </dt>
          <dd className="inline text-secondary-foreground">
            {feature.implemented ? 'Implemented' : 'Not implemented'}
          </dd>
        </div>
        <div>
          <dt className="inline">This version: </dt>
          <dd className="inline text-secondary-foreground">
            {VERSION_SUPPORT[feature.versionSupport]}
          </dd>
        </div>
      </dl>
    </div>
  )
}

/**
 * One adapter feature with a fixed position. Usable features start expanded
 * with their controls; others start collapsed and explain themselves when
 * opened. The content is mounted only while expanded and usable, so an
 * unsupported feature never queries the server.
 */
export function FeatureAccordion({
  feature,
  children,
}: {
  feature: ServerFeatureDto
  children: React.ReactNode
}) {
  const available = feature.availability === 'available'
  const [expanded, setExpanded] = useState(available)
  const panelId = useId()

  return (
    <section
      className="rounded-lg border border-border bg-card"
      data-testid={`feature-${feature.key}`}
      data-expanded={expanded}
    >
      <h3>
        <button
          type="button"
          aria-expanded={expanded}
          aria-controls={panelId}
          onClick={() => setExpanded((value) => !value)}
          className="flex w-full items-start gap-3 px-4 py-3 text-left"
        >
          <svg
            className={`mt-0.5 h-4 w-4 flex-shrink-0 text-muted-foreground transition-transform ${expanded ? 'rotate-90' : ''}`}
            fill="none"
            viewBox="0 0 24 24"
            stroke="currentColor"
            strokeWidth={2}
            aria-hidden="true"
          >
            <path
              strokeLinecap="round"
              strokeLinejoin="round"
              d="M9 5l7 7-7 7"
            />
          </svg>
          <span className="min-w-0 flex-1">
            <span className="block text-sm font-semibold text-foreground">
              {feature.name}
            </span>
            <span className="block text-xs text-muted-foreground">
              {feature.description}
            </span>
          </span>
          <FeatureBadge feature={feature} />
        </button>
      </h3>
      {expanded && (
        <div id={panelId} className="border-t border-border/60 px-4 py-4">
          {available ? (
            children
          ) : (
            <FeatureUnavailableExplanation feature={feature} />
          )}
        </div>
      )}
    </section>
  )
}
