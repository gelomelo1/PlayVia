import type {
  GameDetailsDto,
  ServerDefinitionSummaryDto,
} from '../../api/generated/models'
import { ServerDefinitionCard } from './ServerDefinitionCard'

interface DeploymentTemplatesSectionProps {
  game: GameDetailsDto
  definitions: ServerDefinitionSummaryDto[]
}

export function DeploymentTemplatesSection({
  game,
  definitions,
}: DeploymentTemplatesSectionProps) {
  const handleNavigateToDefinition = (definitionId: string) => {
    // Implement the logic to navigate to the definition detail page with the given definitionId
    console.log(
      `Navigating to definition detail page for definition ID: ${definitionId}`,
    )
  }

  const handleNavigateToCreateServer = (definitionId: string) => {
    // Implement the logic to navigate to the create server page with the given definitionId
    console.log(
      `Navigating to create server page for definition ID: ${definitionId}`,
    )
  }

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
          {definitions.length} definition{definitions.length === 1 ? '' : 's'}
        </span>
      </div>
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
        {definitions.length > 0 ? (
          definitions.map((definition) => (
            <ServerDefinitionCard
              key={definition.id}
              serverDefinition={definition}
              onView={handleNavigateToDefinition}
              onCreate={handleNavigateToCreateServer}
            />
          ))
        ) : (
          <p className="text-sm text-muted-foreground">
            No server definitions are currently available.
          </p>
        )}
      </div>
    </section>
  )
}
