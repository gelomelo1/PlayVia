import { useState } from 'react'
import { useNavigate } from 'react-router'
import type {
  GameDetailsDto,
  ServerDefinitionSummaryDto,
} from '../../api/generated/models'
import { useAuthStore } from '../../contexts/auth-store'
import { useCreateServerNavigation } from '../../hooks/use-create-server-navigation'
import { ServerDefinitionCard } from '../Common/ServerDefinitionCard'

interface DeploymentTemplatesSectionProps {
  game: GameDetailsDto
  definitions: ServerDefinitionSummaryDto[]
}

export function DeploymentTemplatesSection({
  game,
  definitions,
}: DeploymentTemplatesSectionProps) {
  const { user } = useAuthStore()
  const navigate = useNavigate()
  const navigateToCreateServer = useCreateServerNavigation()
  const [selectedGameVersion, setSelectedGameVersion] = useState('')
  const [selectedTags, setSelectedTags] = useState<string[]>([])
  const availableTags = [
    ...new Set(definitions.flatMap((definition) => definition.tags ?? [])),
  ].sort((left, right) => left.localeCompare(right))

  const toggleTag = (tag: string) => {
    setSelectedTags((currentTags) =>
      currentTags.includes(tag)
        ? currentTags.filter((currentTag) => currentTag !== tag)
        : [...currentTags, tag],
    )
  }

  const handleNavigateToDefinition = (definitionId: string) => {
    navigate(`/games/${game.id}/server-definitions/${definitionId}`)
  }

  const handleNavigateToCreateServer = (definitionId: string) => {
    navigateToCreateServer({
      gameId: game.id,
      serverDefinitionId: definitionId,
    })
  }

  const filteredDefinitions = selectedGameVersion
    ? definitions.filter((definition) =>
        definition.supportedGameVersions.includes(selectedGameVersion),
      )
    : definitions
  const fullyFilteredDefinitions =
    selectedTags.length === 0
      ? filteredDefinitions
      : filteredDefinitions.filter((definition) =>
          selectedTags.some((tag) => (definition.tags ?? []).includes(tag)),
        )

  return (
    <section id="server-definitions" className="scroll-mt-20">
      <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-2 mb-5">
        <div>
          <p className="text-xs uppercase tracking-[0.18em] text-primary font-semibold mb-1">
            Deployment templates
          </p>
          <h2 className="font-display font-bold text-2xl sm:text-3xl text-foreground">
            Available Server Definitions
          </h2>
          <p className="text-sm text-muted-foreground mt-1">
            Choose how your {game.name} server is configured and deployed.
          </p>
        </div>
        <span className="text-xs text-muted-foreground">
          {fullyFilteredDefinitions.length} definition
          {fullyFilteredDefinitions.length === 1 ? '' : 's'}
        </span>
      </div>
      {(game.supportedGameVersions.length > 0 || availableTags.length > 0) && (
        <div className="mb-4 flex flex-col gap-3 sm:flex-row sm:items-center">
          {game.supportedGameVersions.length > 0 && (
            <div className="flex flex-col gap-2 sm:flex-row sm:items-center">
              <label
                htmlFor="game-version-filter"
                className="text-xs font-medium text-secondary-foreground"
              >
                Game version
              </label>
              <select
                id="game-version-filter"
                value={selectedGameVersion}
                onChange={(event) => setSelectedGameVersion(event.target.value)}
                className="w-full rounded-md border border-border bg-card px-3 py-2 text-sm text-foreground sm:w-auto"
              >
                <option value="">All supported versions</option>
                {game.supportedGameVersions.map((version) => (
                  <option key={version} value={version}>
                    {version}
                  </option>
                ))}
              </select>
            </div>
          )}
          {availableTags.length > 0 && (
            <fieldset className="min-w-0 flex flex-row flex-wrap items-center gap-3">
              <legend className="float-left mb-0 mr-3 p-0 text-xs font-medium text-secondary-foreground">
                Other tags
              </legend>
              <div className="flex flex-wrap gap-2">
                {availableTags.map((tag) => {
                  const isSelected = selectedTags.includes(tag)
                  return (
                    <button
                      key={tag}
                      type="button"
                      aria-pressed={isSelected}
                      onClick={() => toggleTag(tag)}
                      className={`rounded-full border px-3 py-1 text-xs transition-colors ${
                        isSelected
                          ? 'border-primary bg-primary/20 text-primary'
                          : 'border-border bg-card text-secondary-foreground hover:border-primary/50 hover:text-foreground'
                      }`}
                    >
                      {tag}
                    </button>
                  )
                })}
                {selectedTags.length > 0 && (
                  <button
                    type="button"
                    onClick={() => setSelectedTags([])}
                    className="px-2 py-1 text-xs text-muted-foreground hover:text-foreground"
                  >
                    Clear
                  </button>
                )}
              </div>
            </fieldset>
          )}
        </div>
      )}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
        {fullyFilteredDefinitions.length > 0 ? (
          fullyFilteredDefinitions.map((definition) => (
            <ServerDefinitionCard
              key={definition.id}
              isAuthenticated={!!user}
              serverDefinition={definition}
              versionCount={definition.publishedVersionsCount}
              deployable={
                definition.status === 'published' &&
                definition.publishedVersionsCount > 0
              }
              actionLabel="Create Server"
              onView={handleNavigateToDefinition}
              onAction={handleNavigateToCreateServer}
            />
          ))
        ) : (
          <p className="text-sm text-muted-foreground">
            {selectedGameVersion || selectedTags.length > 0
              ? 'No server definitions match the selected filters.'
              : 'No server definitions are currently available.'}
          </p>
        )}
      </div>
    </section>
  )
}
