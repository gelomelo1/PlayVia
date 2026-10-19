import type { ServerDefinitionDetailsDto } from '../../api/generated/models'

interface BeforeYouDeploySectionProps {
  serverDefinition: ServerDefinitionDetailsDto
}

export function BeforeYouDeploySection({
  serverDefinition,
}: BeforeYouDeploySectionProps) {
  const publishedVersions = serverDefinition.versions.filter(
    (version) => version.status === 'published' && version.isDeployable,
  )
  const recommendedVersion = publishedVersions[0]

  return (
    <aside className="bg-card border border-border rounded-lg p-5 lg:sticky lg:top-20">
      <h2 className="font-display font-bold text-lg text-foreground">
        Before You Deploy
      </h2>
      <p className="text-xs text-muted-foreground mt-1 mb-4">
        Choose the release that best matches your server and existing game data.
      </p>

      <div className="grid grid-cols-2 gap-2 mb-5">
        <div className="rounded-md border border-border bg-secondary/50 p-3">
          <p className="text-[10px] uppercase tracking-wider text-muted-foreground">
            Published
          </p>
          <p className="font-display font-bold text-xl text-foreground mt-1">
            {publishedVersions.length}
          </p>
          <p className="text-[10px] text-muted-foreground">
            deployable releases
          </p>
        </div>
        <div className="rounded-md border border-border bg-secondary/50 p-3">
          <p className="text-[10px] uppercase tracking-wider text-muted-foreground">
            Maintained by
          </p>
          <p className="font-semibold text-sm text-foreground mt-1 truncate">
            {serverDefinition.publisher}
          </p>
          <p className="text-[10px] text-muted-foreground capitalize">
            {serverDefinition.publisherType}
          </p>
        </div>
      </div>

      {recommendedVersion && (
        <div className="rounded-md border border-primary/30 bg-primary/5 p-3 mb-4">
          <div className="flex items-center gap-2">
            <span className="w-2 h-2 rounded-full bg-status-running" />
            <p className="text-[10px] uppercase tracking-wider font-semibold text-primary">
              Recommended release
            </p>
          </div>
          <p className="font-mono font-bold text-foreground mt-2">
            {recommendedVersion.version}
          </p>
          <p className="text-xs text-muted-foreground mt-1 leading-relaxed">
            The newest available deployable release.
          </p>
        </div>
      )}

      <div className="space-y-3 mb-4">
        {[
          [
            'Select a published version',
            'Draft and deprecated releases cannot be used for a new deployment.',
          ],
          [
            'Review the change notes',
            'Check runtime updates and compatibility before choosing a release.',
          ],
          [
            'Configure after selection',
            'Your server settings appear in the next step of the creation flow.',
          ],
        ].map(([title, description], index) => (
          <div key={title} className="flex gap-3">
            <span className="w-5 h-5 rounded-full bg-secondary border border-border text-[10px] font-bold text-primary flex items-center justify-center flex-shrink-0">
              {index + 1}
            </span>
            <div>
              <p className="text-xs font-semibold text-card-foreground">
                {title}
              </p>
              <p className="text-[11px] text-muted-foreground mt-0.5 leading-relaxed">
                {description}
              </p>
            </div>
          </div>
        ))}
      </div>

      <div className="flex items-start gap-2 rounded-md bg-secondary/60 border border-border p-3">
        <svg
          className="w-4 h-4 text-accent flex-shrink-0 mt-0.5"
          fill="none"
          viewBox="0 0 24 24"
          stroke="currentColor"
          strokeWidth={2}
        >
          <path
            strokeLinecap="round"
            strokeLinejoin="round"
            d="M12 16h.01M12 8v5m9-1a9 9 0 11-18 0 9 9 0 0118 0z"
          />
        </svg>
        <p className="text-xs text-muted-foreground leading-relaxed">
          Fields are generated from the selected version manifest.
        </p>
      </div>
    </aside>
  )
}
