import { useEffect, useRef, useState } from 'react'
import ReactMarkdown, { type Components } from 'react-markdown'
import remarkGfm from 'remark-gfm'
import type { ServerDefinitionVersionDetailsDto } from '../../api/generated/models'
import { versionStyles } from '../../styles/tailwind-styles'

const markdownComponents: Components = {
  table: ({ children }) => (
    <div className="max-w-full overflow-x-auto">
      <table className="min-w-full border-collapse">{children}</table>
    </div>
  ),
}

interface ServerDefinitionVersionCardProps {
  isAuthenticated: boolean
  recommended: boolean
  version: ServerDefinitionVersionDetailsDto
  onCreateVersion: (versionId: string) => void
}

export function ServerDefinitionVersionCard({
  isAuthenticated,
  recommended,
  version,
  onCreateVersion,
}: ServerDefinitionVersionCardProps) {
  const [expanded, setExpanded] = useState(false)
  const [hasMoreDescription, setHasMoreDescription] = useState(false)
  const descriptionRef = useRef<HTMLDivElement>(null)
  const tags = version.tags.slice(0, 5)
  const additionalTagCount = Math.max(0, version.tags.length - tags.length)
  const description = version.description || 'No description provided.'

  const handleToggleDescription = () => setExpanded((isExpanded) => !isExpanded)

  useEffect(() => {
    const element = descriptionRef.current
    if (!element) {
      return
    }

    const updateOverflow = () => {
      setHasMoreDescription(
        !expanded && element.scrollHeight > element.clientHeight + 1,
      )
    }

    updateOverflow()
    const observer = new ResizeObserver(updateOverflow)
    observer.observe(element)
    return () => observer.disconnect()
  }, [description, expanded])

  return (
    <article
      className={`flex flex-col rounded-lg border bg-card p-4 transition-all duration-200 ${
        expanded
          ? 'min-h-[18rem] border-primary/50 shadow-lg shadow-primary/5'
          : `h-[18rem] ${recommended ? 'border-primary/50 shadow-lg shadow-primary/5' : 'border-border'}`
      }`}
    >
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="font-mono text-lg font-bold text-foreground">
          {version.version}
        </h3>
        <span
          className={`rounded border px-2 py-0.5 text-[10px] font-semibold uppercase tracking-wider ${versionStyles[version.status]}`}
        >
          {version.status}
        </span>
        {recommended && (
          <span className="rounded bg-primary px-2 py-0.5 text-[10px] font-semibold uppercase tracking-wider text-primary-foreground">
            Recommended
          </span>
        )}
      </div>

      <div
        className="mt-2 flex h-10 flex-wrap content-start gap-1 overflow-hidden"
        aria-label="Version tags"
      >
        {tags.map((tag) => (
          <span
            key={tag}
            title={tag}
            className="max-w-full truncate rounded border border-border bg-secondary px-2 py-0.5 text-[10px] text-secondary-foreground"
          >
            {tag}
          </span>
        ))}
        {additionalTagCount > 0 && (
          <span className="rounded border border-border bg-secondary px-2 py-0.5 text-[10px] text-muted-foreground">
            +{additionalTagCount} more
          </span>
        )}
      </div>

      <div className="relative mt-2">
        <div
          id={`version-description-${version.id}`}
          ref={descriptionRef}
          className={`text-sm leading-relaxed text-secondary-foreground [&>*:first-child]:mt-0 [&>*:last-child]:mb-0 [&_a]:text-accent [&_a]:underline [&_a]:underline-offset-2 [&_blockquote]:my-3 [&_blockquote]:border-l-2 [&_blockquote]:border-primary [&_blockquote]:pl-3 [&_blockquote]:italic [&_code]:rounded [&_code]:bg-secondary [&_code]:px-1 [&_code]:font-mono [&_code]:text-xs [&_h1]:mb-2 [&_h1]:mt-4 [&_h1]:text-xl [&_h1]:font-bold [&_h1]:text-foreground [&_h2]:mb-2 [&_h2]:mt-4 [&_h2]:text-lg [&_h2]:font-bold [&_h2]:text-foreground [&_h3]:mb-1 [&_h3]:mt-3 [&_h3]:text-base [&_h3]:font-semibold [&_h3]:text-foreground [&_h4]:mb-1 [&_h4]:mt-3 [&_h4]:font-semibold [&_h4]:text-foreground [&_hr]:my-3 [&_hr]:border-border [&_input]:mr-2 [&_input]:accent-primary [&_li]:my-1 [&_ol]:my-2 [&_ol]:list-decimal [&_ol]:pl-5 [&_p]:my-2 [&_pre]:my-3 [&_pre]:max-w-full [&_pre]:overflow-x-auto [&_pre]:rounded [&_pre]:bg-secondary [&_pre]:p-3 [&_pre]:text-xs [&_pre_code]:bg-transparent [&_pre_code]:p-0 [&_strong]:font-bold [&_strong]:text-foreground [&_table]:my-3 [&_td]:border [&_td]:border-border [&_td]:px-2 [&_td]:py-1 [&_th]:border [&_th]:border-border [&_th]:bg-secondary [&_th]:px-2 [&_th]:py-1 [&_th]:text-left [&_th]:font-semibold [&_ul]:my-2 [&_ul]:list-disc [&_ul]:pl-5 ${
            expanded ? 'min-h-16' : 'h-16 overflow-hidden'
          }`}
        >
          <ReactMarkdown
            components={markdownComponents}
            remarkPlugins={[remarkGfm]}
          >
            {description}
          </ReactMarkdown>
        </div>
        {hasMoreDescription && (
          <div className="absolute inset-x-0 bottom-0 flex h-10 items-end justify-center bg-gradient-to-b from-transparent via-card/85 to-card pb-1">
            <button
              type="button"
              aria-expanded={false}
              aria-controls={`version-description-${version.id}`}
              onClick={() => setExpanded(true)}
              className="rounded-full border border-primary/30 bg-card px-3 py-1 text-xs font-semibold text-primary shadow-md hover:bg-primary/10"
            >
              Read more <span aria-hidden="true">↓</span>
            </button>
          </div>
        )}
      </div>

      <p className="mt-2 text-[11px] text-muted-foreground">
        Published{' '}
        {new Date(version.publishedAt).toLocaleDateString('en-US', {
          month: 'short',
          day: 'numeric',
          year: 'numeric',
        })}{' '}
        · Manifest schema v{version.manifestSchemaVersion}
      </p>

      <div className="mt-auto flex items-center justify-between gap-2 border-t border-border/70 pt-3">
        {expanded && (
          <button
            type="button"
            aria-expanded={expanded}
            aria-controls={`version-description-${version.id}`}
            onClick={handleToggleDescription}
            className="text-xs font-medium text-secondary-foreground hover:text-foreground"
          >
            Show less
          </button>
        )}
        <button
          type="button"
          onClick={() => onCreateVersion(version.id)}
          disabled={!version.isDeployable}
          title={
            !version.isDeployable
              ? 'This version is not deployable'
              : isAuthenticated
                ? 'Create with this version'
                : 'Log in to create a server'
          }
          className={`rounded-md border px-3 py-2 text-xs font-semibold disabled:cursor-not-allowed disabled:opacity-40 ${
            isAuthenticated
              ? 'border-primary/30 bg-primary/10 text-primary hover:bg-primary hover:text-primary-foreground'
              : 'border-primary/25 bg-primary/10 text-primary/80 hover:bg-primary/20'
          }`}
        >
          Create with this version
        </button>
      </div>
    </article>
  )
}
