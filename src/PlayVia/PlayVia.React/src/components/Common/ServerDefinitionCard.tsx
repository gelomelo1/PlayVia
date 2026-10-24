import type {
  PublisherType,
  ServerDefinitionStatus,
  ServerDefinitionVisibility,
} from '../../api/generated/models'
import { statusStyles } from '../../styles/tailwind-styles'

export interface ServerDefinitionCardData {
  id: string
  name: string
  description: string
  publisher: string
  publisherType: PublisherType
  status: ServerDefinitionStatus
  visibility?: ServerDefinitionVisibility
}

interface ServerDefinitionCardProps {
  isAuthenticated: boolean
  serverDefinition: ServerDefinitionCardData
  versionCount: number
  deployable: boolean
  actionLabel: string
  actionTitle?: string
  onView: (definitionId: string) => void
  onAction: (definitionId: string) => void
}

export function ServerDefinitionCard({
  isAuthenticated,
  serverDefinition,
  versionCount,
  deployable,
  actionLabel,
  actionTitle,
  onView,
  onAction,
}: ServerDefinitionCardProps) {
  return (
    <article
      role="link"
      tabIndex={0}
      onClick={() => onView(serverDefinition.id)}
      onKeyDown={(event) => {
        if (event.target !== event.currentTarget) return
        if (event.key === 'Enter' || event.key === ' ')
          onView(serverDefinition.id)
      }}
      className={`group relative bg-card border rounded-lg p-4 cursor-pointer transition-all hover:-translate-y-0.5 hover:shadow-xl hover:shadow-primary/10 ${
        serverDefinition.publisherType === 'platform'
          ? 'border-primary/30 hover:border-primary/60'
          : 'border-border hover:border-accent/40'
      }`}
    >
      {serverDefinition.publisherType === 'platform' && (
        <div className="absolute inset-y-0 left-0 w-0.5 bg-gradient-to-b from-primary to-accent rounded-l-lg" />
      )}
      <div className="flex items-start justify-between gap-3 mb-3">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2 mb-1.5">
            <span
              className={`text-[10px] uppercase tracking-wider font-bold px-2 py-0.5 rounded border ${
                serverDefinition.publisherType === 'platform'
                  ? 'text-accent bg-accent/10 border-accent/25'
                  : 'text-secondary-foreground bg-secondary border-border'
              }`}
            >
              {serverDefinition.publisherType === 'platform'
                ? 'PlayVia Official'
                : 'Community'}
            </span>
            <span
              className={`text-[10px] uppercase tracking-wider font-semibold px-2 py-0.5 rounded border ${statusStyles[serverDefinition.status]}`}
            >
              {serverDefinition.status === 'published'
                ? 'active'
                : serverDefinition.status}
            </span>
            {serverDefinition.visibility === 'private' && (
              <span className="text-[10px] uppercase tracking-wider font-semibold px-2 py-0.5 rounded border border-border bg-muted text-muted-foreground">
                Private
              </span>
            )}
          </div>
          <h3 className="font-display font-bold text-lg text-foreground group-hover:text-accent transition-colors">
            {serverDefinition.name}
          </h3>
          <p className="text-xs text-muted-foreground mt-1">
            by {serverDefinition.publisher}
          </p>
        </div>
        <svg
          className="w-5 h-5 text-muted-foreground group-hover:text-primary group-hover:translate-x-0.5 transition-all flex-shrink-0"
          fill="none"
          viewBox="0 0 24 24"
          stroke="currentColor"
          strokeWidth={2}
        >
          <path strokeLinecap="round" strokeLinejoin="round" d="M9 5l7 7-7 7" />
        </svg>
      </div>

      <p className="text-sm text-secondary-foreground leading-relaxed line-clamp-2 min-h-10">
        {serverDefinition.description || 'No description provided.'}
      </p>

      <div className="flex flex-wrap items-center justify-between gap-3 mt-4 pt-3 border-t border-border/70">
        <span className="text-xs text-muted-foreground">
          <strong className="text-card-foreground font-mono">
            {versionCount}
          </strong>{' '}
          published version
          {versionCount === 1 ? '' : 's'}
        </span>
        <div
          className="flex items-center gap-2"
          onClick={(event) => event.stopPropagation()}
        >
          <button
            type="button"
            onClick={() => onView(serverDefinition.id)}
            className="text-xs font-medium text-secondary-foreground hover:text-foreground px-2 py-1.5"
          >
            View Details
          </button>
          <button
            type="button"
            onClick={() => onAction(serverDefinition.id)}
            disabled={!deployable}
            title={
              deployable
                ? (actionTitle ??
                  (isAuthenticated
                    ? 'Create with this definition'
                    : 'Log in to create a server'))
                : 'This definition is not currently deployable'
            }
            className={`text-xs font-semibold text-primary px-3 py-1.5 rounded-md bg-primary/10 border border-primary/30 disabled:opacity-40 disabled:cursor-not-allowed disabled:hover:bg-primary/10 disabled:hover:text-primary ${
              isAuthenticated
                ? 'hover:bg-primary hover:text-primary-foreground shadow-primary/20'
                : 'border-primary/25 text-primary/80 shadow-transparent hover:bg-primary/20'
            }`}
          >
            {actionLabel}
          </button>
        </div>
      </div>
    </article>
  )
}
