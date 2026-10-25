import { useMemo, useState } from 'react'
import { useNavigate } from 'react-router'
import { useCreateServerNavigation } from '../../hooks/use-create-server-navigation'
import { useAuthStore } from '../../contexts/auth-store'
import ConfigurationField from '../Common/ConfigurationField'
import { ServerDefinitionCard } from '../Common/ServerDefinitionCard'
import { ServerDefinitionVersionCard } from '../Common/ServerDefinitionVersionCard'
import { ReviewCard } from '../Common/ReviewCard'
import { ReviewRow } from '../Common/ReviewRow'
import { StepHeading } from '../Common/StepHeading'
import { WizardActions } from '../Common/WizardActions'
import { WizardBack } from '../Common/WizardBack'
import {
  useCreateServerWizard,
  type CreateServerStep,
  type HostingTarget,
} from '../../contexts/create-server-wizard-context'
import {
  useCreateServerSubmission,
  useSaveServerDraft,
} from '../../hooks/use-create-server-submission'
import type { ApiProblem } from '../../utils/api-problem'
import { HOSTING_MODE_LABELS } from '../../constants/hosting-modes'
import { InlineAlert } from '../Common/InlineAlert'

const WIZARD_STEPS: { id: CreateServerStep; label: string }[] = [
  { id: 'game', label: 'Game' },
  { id: 'definition', label: 'Definition' },
  { id: 'version', label: 'Version' },
  { id: 'configure', label: 'Configure' },
  { id: 'hosting', label: 'Hosting' },
  { id: 'review', label: 'Review' },
]

const BASE_BUTTON =
  'rounded-md border border-border bg-secondary px-5 py-2.5 text-sm font-medium text-secondary-foreground hover:text-foreground'

export function CreateServerProgress() {
  const { goToStep, step } = useCreateServerWizard()
  const activeIndex = WIZARD_STEPS.findIndex((item) => item.id === step)

  return (
    <nav
      aria-label="Create server steps"
      className="mb-7 overflow-x-auto rounded-lg border border-border bg-card p-3 sm:p-4"
    >
      <ol className="flex min-w-max items-center">
        {WIZARD_STEPS.map((item, index) => {
          const completed = index < activeIndex
          const active = item.id === step
          const content = (
            <>
              <span
                className={`flex h-7 w-7 items-center justify-center rounded-full border text-xs font-bold ${
                  completed
                    ? 'border-primary bg-primary text-primary-foreground'
                    : active
                      ? 'border-primary bg-primary/15 text-primary'
                      : 'border-border bg-secondary text-muted-foreground'
                }`}
              >
                {completed ? (
                  <svg
                    className="h-3.5 w-3.5"
                    fill="none"
                    viewBox="0 0 24 24"
                    stroke="currentColor"
                    strokeWidth={3}
                  >
                    <path
                      strokeLinecap="round"
                      strokeLinejoin="round"
                      d="M5 13l4 4L19 7"
                    />
                  </svg>
                ) : (
                  index + 1
                )}
              </span>
              <span
                className={`text-xs font-medium sm:text-sm ${
                  active
                    ? 'text-foreground'
                    : completed
                      ? 'text-foreground/80 group-hover:text-foreground'
                      : 'text-muted-foreground'
                }`}
              >
                {item.label}
              </span>
            </>
          )
          return (
            <li key={item.id} className="flex items-center">
              {completed ? (
                <button
                  type="button"
                  onClick={() => goToStep(item.id)}
                  className="group flex items-center gap-2"
                  aria-label={`Go back to ${item.label}`}
                >
                  {content}
                </button>
              ) : (
                <div
                  className="flex items-center gap-2"
                  aria-current={active ? 'step' : undefined}
                >
                  {content}
                </div>
              )}
              {index < WIZARD_STEPS.length - 1 && (
                <span
                  className={`mx-2 h-px w-8 sm:w-14 ${completed ? 'bg-primary' : 'bg-border'}`}
                />
              )}
            </li>
          )
        })}
      </ol>
    </nav>
  )
}

export function GameSelectionSection() {
  const { games, selectGame } = useCreateServerWizard()
  const navigateToCreateServer = useCreateServerNavigation()
  const [search, setSearch] = useState('')
  const filteredGames = useMemo(() => {
    const query = search.trim().toLowerCase()
    return games.filter(
      (game) =>
        !query ||
        game.name.toLowerCase().includes(query) ||
        game.tags.some((tag) => tag.toLowerCase().includes(query)),
    )
  }, [games, search])

  return (
    <section>
      <StepHeading
        title="Select a game"
        description="Start with the game you want to host."
      />
      <div className="relative mb-4">
        <svg
          className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
          fill="none"
          viewBox="0 0 24 24"
          stroke="currentColor"
          strokeWidth={2}
        >
          <path
            strokeLinecap="round"
            strokeLinejoin="round"
            d="M21 21l-6-6m2-5a7 7 0 11-14 0 7 7 0 0114 0z"
          />
        </svg>
        <input
          value={search}
          onChange={(event) => setSearch(event.target.value)}
          placeholder="Search games..."
          className="w-full rounded-lg border border-border bg-card py-2.5 pl-9 pr-4 text-sm text-foreground placeholder:text-muted-foreground"
        />
      </div>
      {filteredGames.length > 0 ? (
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
          {filteredGames.map((game) => {
            const definitionCount =
              game.officialDefinitionCount + game.communityDefinitionCount
            return (
              <button
                key={game.id}
                type="button"
                onClick={() => {
                  selectGame(game.id)
                  navigateToCreateServer({ gameId: game.id })
                }}
                className="group flex items-center gap-3 rounded-lg border border-border bg-card p-3 text-left hover:border-primary/50 hover:bg-primary/5"
              >
                {game.coverImage ? (
                  <img
                    src={game.coverImage}
                    alt=""
                    className="h-16 w-12 rounded-md object-cover"
                  />
                ) : (
                  <span
                    aria-hidden="true"
                    className="h-16 w-12 rounded-md bg-secondary"
                  />
                )}
                <span className="min-w-0">
                  <span className="block truncate font-display font-bold text-foreground group-hover:text-accent">
                    {game.name || 'Game metadata unavailable'}
                  </span>
                  <span className="mt-1 block text-xs text-muted-foreground">
                    {game.genre || 'Genre unavailable'} · {definitionCount}{' '}
                    definition{definitionCount === 1 ? '' : 's'}
                  </span>
                </span>
              </button>
            )
          })}
        </div>
      ) : (
        <div className="rounded-lg border border-border bg-card px-5 py-10 text-center">
          <p className="text-sm text-muted-foreground">
            {games.length === 0
              ? 'No games are available for server creation.'
              : 'No games match your search.'}
          </p>
          {games.length > 0 && search && (
            <button
              type="button"
              onClick={() => setSearch('')}
              className="mt-3 text-sm text-primary hover:underline"
            >
              Clear search
            </button>
          )}
        </div>
      )}
    </section>
  )
}

export function DefinitionSelectionSection() {
  const { data, goToStep, selectedGame, selectDefinition } =
    useCreateServerWizard()
  const navigateToCreateServer = useCreateServerNavigation()
  const navigate = useNavigate()
  const user = useAuthStore((state) => state.user)
  const definitions = data?.definitions ?? []

  return (
    <section>
      <StepHeading
        title="Select a server definition"
        description={`Choose a maintained deployment template for ${selectedGame?.name || 'this game'}.`}
      />
      {definitions.length > 0 ? (
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
          {definitions.map((definition) => (
            <ServerDefinitionCard
              key={definition.id}
              isAuthenticated={!!user}
              serverDefinition={definition}
              versionCount={definition.versions.length}
              deployable={definition.versions.length > 0}
              actionLabel="Select Definition"
              actionTitle="Select this definition"
              onView={() =>
                navigate(
                  `/games/${definition.gameId}/server-definitions/${definition.id}`,
                )
              }
              onAction={() => {
                selectDefinition(definition)
                navigateToCreateServer({
                  gameId: definition.gameId,
                  serverDefinitionId: definition.id,
                })
              }}
            />
          ))}
        </div>
      ) : (
        <div className="rounded-lg border border-border bg-card px-5 py-10 text-center">
          <p className="text-sm text-muted-foreground">
            No selectable server definitions are currently available for this
            game.
          </p>
        </div>
      )}
      <WizardBack onClick={() => goToStep('game')} />
    </section>
  )
}

export function VersionSelectionSection() {
  const { goToStep, selectedDefinition, selectVersion } =
    useCreateServerWizard()
  const navigateToCreateServer = useCreateServerNavigation()
  const user = useAuthStore((state) => state.user)
  const versions = selectedDefinition?.versions ?? []

  return (
    <section>
      <StepHeading
        title="Select a version"
        description="Only published versions ready for new servers are available."
      />
      {versions.length > 0 ? (
        <div className="space-y-2">
          {versions.map((version, index) => (
            <ServerDefinitionVersionCard
              key={version.id}
              compact
              isAuthenticated={!!user}
              recommended={index === 0}
              version={version}
              isDeployable
              actionLabel="Select version"
              actionTitle="Select this version"
              onAction={() => {
                selectVersion(version)
                navigateToCreateServer({
                  gameId: selectedDefinition?.gameId,
                  serverDefinitionId: selectedDefinition?.id,
                  versionId: version.id,
                })
              }}
            />
          ))}
        </div>
      ) : (
        <div className="rounded-lg border border-border bg-card px-5 py-10 text-center">
          <p className="text-sm text-muted-foreground">
            No selectable versions are available for this definition.
          </p>
        </div>
      )}
      <WizardBack onClick={() => goToStep('definition')} />
    </section>
  )
}

export function ConfigurationSection() {
  const {
    fields,
    configurationErrors,
    hasConfigurationErrors,
    goToStep,
    selectedVersion,
    serverName,
    setFieldValue,
    setServerName,
  } = useCreateServerWizard()
  const sections = [...new Set(fields.map((field) => field.section))]
  const errorsByField = new Map(
    configurationErrors.map((error) => [error.id, error]),
  )

  return (
    <section className="space-y-5">
      <StepHeading
        title="Configure your server"
        description={`Settings are provided by the ${selectedVersion?.version || 'selected'} user manifest.`}
      />
      <div className="rounded-lg border border-border bg-card p-5">
        <label
          htmlFor="create-server-name"
          className="mb-1.5 block text-sm font-medium text-card-foreground"
        >
          Server Name
        </label>
        <input
          id="create-server-name"
          value={serverName}
          onChange={(event) => setServerName(event.target.value)}
          className="w-full rounded-md border border-border bg-secondary px-3 py-2 text-sm text-foreground"
        />
      </div>
      {selectedVersion?.configurationWarning && (
        <div
          className="rounded-lg border border-status-error/30 bg-status-error/10 p-4 text-sm text-status-error"
          role="status"
        >
          {selectedVersion.configurationWarning}
        </div>
      )}
      {sections.length > 0
        ? sections.map((section) => (
            <div
              key={section}
              className="rounded-lg border border-border bg-card p-5"
            >
              <h2 className="mb-4 flex items-center gap-2 font-display text-base font-semibold text-foreground">
                <span className="h-4 w-1 rounded-full bg-primary/60" />
                {section}
              </h2>
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                {fields
                  .filter((field) => field.section === section)
                  .map((field) => (
                    <div
                      key={field.id}
                      className={
                        [
                          'textarea',
                          'radio',
                          'multi-select',
                          'multi-autocomplete',
                        ].includes(field.type)
                          ? 'sm:col-span-2'
                          : ''
                      }
                    >
                      <ConfigurationField
                        field={field}
                        onChange={setFieldValue}
                        error={
                          errorsByField.has(field.id)
                            ? {
                                invalid: true,
                                message: errorsByField.get(field.id)?.message,
                              }
                            : undefined
                        }
                      />
                    </div>
                  ))}
              </div>
            </div>
          ))
        : !selectedVersion?.configurationWarning && (
            <div className="rounded-lg border border-border bg-card p-5 text-sm text-muted-foreground">
              This version does not define additional configuration fields.
            </div>
          )}
      {hasConfigurationErrors && (
        <div
          className="rounded-lg border border-status-error/30 bg-status-error/10 p-4 text-sm text-status-error"
          role="alert"
        >
          There are input errors. Fix them before you choose hosting.
        </div>
      )}
      <SaveDraftBar />
      <WizardActions
        onBack={() => goToStep('version')}
        onNext={() => goToStep('hosting')}
        nextLabel="Choose Hosting"
      />
    </section>
  )
}

const HOSTING_OPTIONS: {
  id: HostingTarget
  name: string
  description: string
  details: string[]
  available: boolean
}[] = [
  {
    id: 'test',
    name: 'Test',
    description:
      'Runs the server with Docker on the machine that runs PlayVia. Intended for development and testing.',
    details: ['Docker on the PlayVia backend', 'Reachable from that machine'],
    available: true,
  },
  {
    id: 'local',
    name: 'Local',
    description:
      'Run the server on your own machine through the PlayVia agent.',
    details: ['User-controlled environment'],
    available: false,
  },
  {
    id: 'byoc',
    name: 'BYOC',
    description: 'Use your own cloud infrastructure.',
    details: ['Connect a cloud provider account'],
    available: false,
  },
  {
    id: 'playViaHosted',
    name: 'PlayVia Hosted',
    description: 'Infrastructure provided and managed by PlayVia.',
    details: ['Managed by PlayVia'],
    available: false,
  },
]

export function HostingSection() {
  const {
    cloudProvider,
    goToStep,
    hostingTarget,
    setCloudProvider,
    setHostingTarget,
  } = useCreateServerWizard()
  const selectedIsAvailable = HOSTING_OPTIONS.some(
    (option) => option.id === hostingTarget && option.available,
  )

  return (
    <section>
      <StepHeading
        title="Choose hosting"
        description="Select where this server runs. Only Test hosting is available at the moment."
      />
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-4">
        {HOSTING_OPTIONS.map((option) => (
          <button
            key={option.id}
            disabled={!option.available}
            type="button"
            aria-pressed={hostingTarget === option.id}
            onClick={() => setHostingTarget(option.id)}
            className={`rounded-lg border-2 p-4 text-left transition-all disabled:cursor-not-allowed disabled:opacity-60 ${
              hostingTarget === option.id
                ? 'border-primary bg-primary/10'
                : 'border-border bg-card hover:border-primary/40 disabled:hover:border-border'
            }`}
          >
            <div className="flex items-center justify-between gap-2">
              <h3 className="font-display font-bold text-foreground">
                {option.name}
              </h3>
              {hostingTarget === option.id ? (
                <span
                  aria-hidden="true"
                  className="flex h-5 w-5 items-center justify-center rounded-full bg-primary text-primary-foreground"
                >
                  ✓
                </span>
              ) : (
                !option.available && (
                  <span className="rounded border border-border bg-secondary px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wider text-muted-foreground">
                    Not yet available
                  </span>
                )
              )}
            </div>
            <p className="mt-2 min-h-8 text-xs text-muted-foreground">
              {option.description}
            </p>
            <ul className="mt-3 space-y-1.5">
              {option.details.map((detail) => (
                <li
                  key={detail}
                  className="flex items-center gap-2 text-xs text-secondary-foreground"
                >
                  <span className="h-1 w-1 rounded-full bg-accent" />
                  {detail}
                </li>
              ))}
            </ul>
          </button>
        ))}
      </div>
      {hostingTarget === 'byoc' && (
        <div className="mt-5 rounded-lg border border-border bg-card p-5">
          <label
            htmlFor="cloud-provider"
            className="mb-2 block text-sm font-semibold text-foreground"
          >
            Cloud provider
          </label>
          <select
            id="cloud-provider"
            value={cloudProvider}
            onChange={(event) =>
              setCloudProvider(event.target.value === 'azure' ? 'azure' : 'aws')
            }
            className="w-full cursor-pointer rounded-md border border-border bg-secondary px-3 py-2 text-sm text-foreground sm:w-auto"
          >
            <option value="aws">Amazon Web Services (AWS)</option>
            <option value="azure">Microsoft Azure</option>
          </select>
        </div>
      )}
      <SaveDraftBar className="mt-6" />
      <WizardActions
        className="mt-4"
        onBack={() => goToStep('configure')}
        onNext={() => goToStep('review')}
        nextLabel="Review Server"
        nextDisabled={!selectedIsAvailable}
      />
    </section>
  )
}

function ApiProblemAlert({ problem }: { problem: ApiProblem }) {
  const details = problem.issues.filter(
    (issue) => issue.message !== problem.message,
  )
  return (
    <InlineAlert tone="error" title={problem.message}>
      {details.length > 0 && (
        <ul className="list-disc space-y-1 pl-5">
          {details.map((issue, index) => (
            <li key={`${issue.code}-${index}`}>{issue.message}</li>
          ))}
        </ul>
      )}
    </InlineAlert>
  )
}

export function SaveDraftBar({ className = '' }: { className?: string }) {
  const { save, isSaving, savedAt, problem, draftId } = useSaveServerDraft()
  return (
    <div className={`space-y-3 ${className}`}>
      {problem && <ApiProblemAlert problem={problem} />}
      <div className="flex flex-wrap items-center justify-end gap-3">
        {savedAt && !problem && (
          <span className="text-xs text-muted-foreground" role="status">
            Draft saved at {savedAt.toLocaleTimeString()}. It is listed under My
            Servers → Drafts.
          </span>
        )}
        <button
          type="button"
          onClick={() => void save()}
          disabled={isSaving}
          className="rounded-md border border-border bg-secondary px-4 py-2 text-sm font-medium text-secondary-foreground hover:text-foreground disabled:cursor-wait disabled:opacity-60"
        >
          {isSaving ? 'Saving…' : draftId ? 'Update draft' : 'Save as draft'}
        </button>
      </div>
    </div>
  )
}

export function ReviewSection() {
  const {
    cloudProvider,
    fields,
    goToStep,
    hostingTarget,
    selectedDefinition,
    selectedGame,
    selectedVersion,
    serverName,
  } = useCreateServerWizard()
  const navigate = useNavigate()
  const { submit, isSubmitting, accepted, problem, secondsUntilRedirect } =
    useCreateServerSubmission()

  return (
    <section>
      <StepHeading
        title="Review your server"
        description="Confirm your selections. Creating the server provisions and starts it on the selected hosting."
      />
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
        <ReviewCard title="Server">
          <ReviewRow label="Name" value={serverName || 'Not specified'} />
          <ReviewRow label="Game" value={selectedGame?.name || 'Unavailable'} />
          <ReviewRow
            label="Definition"
            value={selectedDefinition?.name || 'Unavailable'}
          />
          <ReviewRow
            label="Version"
            value={selectedVersion?.version || 'Unavailable'}
            mono
          />
        </ReviewCard>
        <ReviewCard title="Hosting">
          <ReviewRow
            label="Target"
            value={HOSTING_MODE_LABELS[hostingTarget]}
          />
          {hostingTarget === 'byoc' && (
            <ReviewRow
              label="Cloud provider"
              value={cloudProvider === 'aws' ? 'AWS' : 'Azure'}
            />
          )}
          {hostingTarget === 'test' && (
            <p className="pt-2 text-xs text-muted-foreground">
              The server runs in Docker on the PlayVia backend machine.
            </p>
          )}
        </ReviewCard>
      </div>
      <div className="mt-4 rounded-lg border border-border bg-card p-5">
        <h3 className="mb-3 text-xs font-semibold uppercase tracking-wider text-muted-foreground">
          Configuration
        </h3>
        {fields.length > 0 ? (
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {fields.map((field) => (
              <div key={field.id}>
                <p className="text-xs text-muted-foreground">{field.label}</p>
                <p className="mt-0.5 truncate font-mono text-sm text-foreground">
                  {typeof field.value === 'boolean'
                    ? field.value
                      ? 'Enabled'
                      : 'Disabled'
                    : String(field.value)}
                </p>
              </div>
            ))}
          </div>
        ) : (
          <p className="text-sm text-muted-foreground">
            No configuration values are defined.
          </p>
        )}
      </div>
      {accepted ? (
        <div className="mt-6">
          <InlineAlert
            tone="success"
            title="Server creation has started"
            action={
              <button
                type="button"
                onClick={() => navigate('/my-servers')}
                className="rounded-md bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90"
              >
                Go to My Servers
              </button>
            }
          >
            PlayVia is now preparing your server. This can take a few minutes;
            you can follow each step on its card in My Servers. Opening My
            Servers in {secondsUntilRedirect} second
            {secondsUntilRedirect === 1 ? '' : 's'}…
          </InlineAlert>
        </div>
      ) : (
        <>
          {problem && (
            <div className="mt-6">
              <ApiProblemAlert problem={problem} />
            </div>
          )}
          <SaveDraftBar className="mt-6" />
          <div className="mt-4 flex items-center justify-between gap-3">
            <button
              type="button"
              onClick={() => goToStep('hosting')}
              disabled={isSubmitting}
              className={BASE_BUTTON}
            >
              Back
            </button>
            <button
              type="button"
              onClick={() => void submit()}
              disabled={isSubmitting || !selectedVersion}
              className="rounded-md bg-primary px-7 py-2.5 text-sm font-bold text-primary-foreground shadow-lg shadow-primary/25 hover:bg-primary/90 disabled:cursor-wait disabled:opacity-60"
            >
              {isSubmitting ? 'Creating…' : 'Create Server'}
            </button>
          </div>
        </>
      )}
    </section>
  )
}
