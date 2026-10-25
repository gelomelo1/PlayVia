import { useEffect, useMemo, useRef, type ReactNode } from 'react'
import { isAxiosError } from 'axios'
import { useNavigate, useParams, useSearchParams } from 'react-router'
import {
  useGetApiGames,
  useGetApiGamesIdCreate,
} from '../api/generated/game/game'
import {
  useGetApiGamesGameIdServerDefinitionsServerDefinitionIdCreate,
  useGetApiGamesGameIdServerDefinitionsServerDefinitionIdCreateVersionId,
} from '../api/generated/server-definition/server-definition'
import { useGetApiMyServersDraftsDraftId } from '../api/generated/server-drafts/server-drafts'
import { InlineAlert } from '../components/Common/InlineAlert'
import Breadcrumbs from '../components/Common/Breadcrumbs'
import { NotFoundMessage } from '../components/Common/NotFoundMessage'
import {
  ConfigurationSection,
  CreateServerProgress,
  DefinitionSelectionSection,
  GameSelectionSection,
  HostingSection,
  ReviewSection,
  VersionSelectionSection,
} from '../components/CreateServer/CreateServerSteps'
import { CreateServerSkeleton } from '../components/CreateServer/CreateServerSkeleton'
import { UUID_PATTERN } from '../constants/guid-regex'
import type { CreateServerWithGameDto } from '../api/generated/models'
import {
  useCreateServerWizard,
  type CreateServerStep,
  type CreateServerWizardData,
} from '../contexts/create-server-wizard-context'

export type CreateServerRoute = 'games' | 'game' | 'definition' | 'version'

function hasRequiredData(
  data: CreateServerWizardData | null,
  route: CreateServerRoute,
  gameId?: string,
  definitionId?: string,
  versionId?: string,
) {
  if (!data || !gameId || data.game.id !== gameId) return false
  const definition = data.definitions.find(
    (item) => item.id === definitionId && item.gameId === gameId,
  )
  if (route === 'game') return data.scope === 'game'
  if (route === 'definition') {
    return (
      (data.scope === 'game' || data.scope === 'definition') &&
      definition !== undefined
    )
  }
  if (route === 'version') {
    return (
      definition !== undefined &&
      definition.versions.some((version) => version.id === versionId)
    )
  }
  return false
}

function normalizeGameResponse(
  response: CreateServerWithGameDto | undefined,
): CreateServerWizardData | undefined {
  return response
    ? {
        scope: 'game',
        game: response.game,
        definitions: response.serverDefinitions,
      }
    : undefined
}

function getRouteStep(route: CreateServerRoute): CreateServerStep {
  switch (route) {
    case 'games':
      return 'game'
    case 'game':
      return 'definition'
    case 'definition':
      return 'version'
    case 'version':
      return 'configure'
  }
}

function isValidOptionalId(value: string | undefined) {
  return value === undefined || UUID_PATTERN.test(value)
}

export function CreateServerWizardPage({
  route,
}: {
  route: CreateServerRoute
}) {
  const { gameId, serverDefinitionId, versionId } = useParams<{
    gameId: string
    serverDefinitionId: string
    versionId: string
  }>()
  const navigate = useNavigate()
  const [searchParams] = useSearchParams()
  const wizard = useCreateServerWizard()
  const {
    applyDraft,
    initializeRouteSelection,
    setData,
    setEntryStep,
    setGames,
  } = wizard
  // A draft opened from My Servers; its values replace the version defaults once.
  const draftParam = searchParams.get('draft')
  const draftId =
    draftParam && UUID_PATTERN.test(draftParam) ? draftParam : undefined
  const draftQuery = useGetApiMyServersDraftsDraftId(draftId ?? '', {
    query: {
      enabled: draftId !== undefined,
      staleTime: Infinity,
      retry: false,
    },
  })
  const appliedDraft = useRef<string | null>(null)
  const validGameId = route === 'games' || UUID_PATTERN.test(gameId ?? '')
  const validDefinitionId =
    route !== 'definition' && route !== 'version'
      ? true
      : UUID_PATTERN.test(serverDefinitionId ?? '')
  const validVersionId =
    route !== 'version' || UUID_PATTERN.test(versionId ?? '')

  const currentDataIsSufficient = hasRequiredData(
    wizard.data,
    route,
    gameId,
    serverDefinitionId,
    versionId,
  )
  const shouldQueryGame =
    route === 'game' && validGameId && !currentDataIsSufficient
  const shouldQueryDefinition =
    route === 'definition' &&
    validGameId &&
    validDefinitionId &&
    !currentDataIsSufficient
  const shouldQueryVersion =
    route === 'version' &&
    validGameId &&
    validDefinitionId &&
    validVersionId &&
    !currentDataIsSufficient

  const gamesQuery = useGetApiGames({
    query: { enabled: route === 'games' },
  })
  const gameQuery = useGetApiGamesIdCreate(gameId ?? '', {
    query: { enabled: shouldQueryGame },
  })
  const definitionQuery =
    useGetApiGamesGameIdServerDefinitionsServerDefinitionIdCreate(
      gameId ?? '',
      serverDefinitionId ?? '',
      { query: { enabled: shouldQueryDefinition } },
    )
  const versionQuery =
    useGetApiGamesGameIdServerDefinitionsServerDefinitionIdCreateVersionId(
      gameId ?? '',
      serverDefinitionId ?? '',
      versionId ?? '',
      { query: { enabled: shouldQueryVersion } },
    )

  const queriedData = useMemo<CreateServerWizardData | undefined>(() => {
    if (shouldQueryGame && gameQuery.data) {
      return normalizeGameResponse(gameQuery.data)
    }
    if (shouldQueryDefinition && definitionQuery.data) {
      return {
        scope: 'definition',
        game: definitionQuery.data.game,
        definitions: [definitionQuery.data.serverDefinition],
        routeDefinitionId: serverDefinitionId,
      }
    }
    if (shouldQueryVersion && versionQuery.data) {
      return {
        scope: 'version',
        game: versionQuery.data.game,
        definitions: [versionQuery.data.serverDefinition],
        routeDefinitionId: serverDefinitionId,
        routeVersionId: versionId,
      }
    }
    return undefined
  }, [
    definitionQuery.data,
    gameQuery.data,
    serverDefinitionId,
    shouldQueryDefinition,
    shouldQueryGame,
    shouldQueryVersion,
    versionId,
    versionQuery.data,
  ])

  const routeData = currentDataIsSufficient ? wizard.data : queriedData
  const routeDataIsValid =
    route === 'games' ||
    (routeData !== null &&
      routeData !== undefined &&
      routeData.game.id === gameId &&
      (route === 'game' ||
        routeData.definitions.some(
          (definition) =>
            definition.id === serverDefinitionId &&
            definition.gameId === gameId &&
            (route !== 'version' ||
              definition.versions.some((version) => version.id === versionId)),
        )))

  const stateIsReady =
    route !== 'games' &&
    wizard.data !== null &&
    wizard.data.game.id === gameId &&
    (route === 'game' ||
      wizard.data.definitions.some(
        (definition) =>
          definition.id === serverDefinitionId &&
          (route !== 'version' ||
            definition.versions.some((version) => version.id === versionId)),
      ))

  useEffect(() => {
    const draft = draftQuery.data
    if (!stateIsReady || !draft || appliedDraft.current === draft.id) return
    appliedDraft.current = draft.id
    applyDraft(draft)
  }, [applyDraft, draftQuery.data, stateIsReady])

  useEffect(() => {
    setEntryStep(getRouteStep(route))
  }, [route, setEntryStep])

  useEffect(() => {
    if (gamesQuery.data) setGames(gamesQuery.data)
  }, [gamesQuery.data, setGames])

  useEffect(() => {
    if (!routeData || route === 'games' || !routeDataIsValid) return
    setData(routeData)
    initializeRouteSelection(gameId, serverDefinitionId, versionId, routeData)
  }, [
    gameId,
    initializeRouteSelection,
    route,
    routeData,
    routeDataIsValid,
    serverDefinitionId,
    setData,
    versionId,
  ])

  const activeQuery =
    route === 'games'
      ? gamesQuery
      : route === 'game'
        ? gameQuery
        : route === 'definition'
          ? definitionQuery
          : versionQuery
  const isPending =
    route === 'games'
      ? gamesQuery.isPending
      : !currentDataIsSufficient && activeQuery.isPending
  const isError =
    route === 'games'
      ? gamesQuery.isError
      : !currentDataIsSufficient && activeQuery.isError
  const error = activeQuery.error
  const isFetching =
    route === 'games'
      ? gamesQuery.isFetching
      : !currentDataIsSufficient && activeQuery.isFetching
  const refetch = activeQuery.refetch

  if (
    !isValidOptionalId(gameId) ||
    !isValidOptionalId(serverDefinitionId) ||
    !isValidOptionalId(versionId) ||
    !validGameId ||
    !validDefinitionId ||
    !validVersionId
  ) {
    return (
      <NotFoundMessage
        title="Create Server address is invalid"
        message="The game, server definition, or version address is invalid."
        onBack={() => navigate('/games')}
      />
    )
  }

  if (isPending) return <CreateServerSkeleton />

  if (isError) {
    if (isAxiosError(error) && error.response?.status === 404) {
      return (
        <NotFoundMessage
          title="Selection not found"
          message="The selected game, server definition, or version is unavailable for new servers."
          onBack={() => navigate('/games')}
        />
      )
    }

    return (
      <NotFoundMessage
        title="Unable to load server creation data"
        message="There was a problem retrieving the selections required for this step."
        onBack={() => navigate('/games')}
        onRetry={() => void refetch()}
        retrying={isFetching}
      />
    )
  }

  if (route === 'games') {
    return (
      <CreateServerWizardFrame>
        <GameSelectionSection />
      </CreateServerWizardFrame>
    )
  }

  if (!routeData || !routeDataIsValid) {
    if (!currentDataIsSufficient && activeQuery.isPending) {
      return <CreateServerSkeleton />
    }

    return (
      <NotFoundMessage
        title="Selection not found"
        message="The selected game, server definition, or version does not belong to this creation route."
        onBack={() => navigate('/games')}
      />
    )
  }

  if (!stateIsReady || (draftId !== undefined && draftQuery.isPending)) {
    return <CreateServerSkeleton />
  }

  const selectedGame = wizard.selectedGame
  const selectedDefinition = wizard.selectedDefinition
  const selectedVersion = wizard.selectedVersion
  const breadcrumbs = [
    { label: 'Games', onClick: () => navigate('/games') },
    ...(selectedGame
      ? [
          {
            label: selectedGame.name || 'Game',
            onClick: () => navigate(`/games/${selectedGame.id}`),
          },
        ]
      : []),
    ...(selectedDefinition
      ? [
          {
            label: 'Server Definitions',
            onClick: () => navigate(`/games/${selectedGame?.id}`),
          },
          { label: selectedDefinition.name },
        ]
      : []),
    { label: 'Create Server' },
  ]

  return (
    <div className="mx-auto w-full max-w-screen-xl flex-1 px-4 py-6 sm:px-6">
      <Breadcrumbs items={breadcrumbs} />
      <div className="mb-6 flex flex-col justify-between gap-3 sm:flex-row sm:items-end">
        <div>
          <p className="mb-1 text-xs font-semibold uppercase tracking-[0.18em] text-primary">
            Guided deployment
          </p>
          <h1 className="font-display text-3xl font-extrabold text-foreground">
            Create a Server
          </h1>
          <p className="mt-1 text-sm text-muted-foreground">
            {selectedGame && selectedDefinition && selectedVersion
              ? `${selectedGame.name} · ${selectedDefinition.name} · ${selectedVersion.version}`
              : 'Choose a game, definition, and deployable version.'}
          </p>
        </div>
        <button
          type="button"
          onClick={() => navigate('/games')}
          className="self-start text-sm text-muted-foreground hover:text-foreground"
        >
          Cancel
        </button>
      </div>
      {draftQuery.isError && (
        <div className="mb-5">
          <InlineAlert tone="error" title="The saved draft could not be loaded">
            It may have been deleted. You can continue with the default values.
          </InlineAlert>
        </div>
      )}
      {wizard.draftId && (
        <p className="mb-3 text-xs text-muted-foreground" role="status">
          Editing a saved draft. Saving updates it; creating the server removes
          it.
        </p>
      )}
      <CreateServerProgress />
      {wizard.step === 'definition' && <DefinitionSelectionSection />}
      {wizard.step === 'version' && <VersionSelectionSection />}
      {wizard.step === 'configure' && <ConfigurationSection />}
      {wizard.step === 'hosting' && <HostingSection />}
      {wizard.step === 'review' && <ReviewSection />}
    </div>
  )
}

function CreateServerWizardFrame({ children }: { children: ReactNode }) {
  const navigate = useNavigate()
  return (
    <div className="mx-auto w-full max-w-screen-xl flex-1 px-4 py-6 sm:px-6">
      <Breadcrumbs
        items={[
          { label: 'Games', onClick: () => navigate('/games') },
          { label: 'Create Server' },
        ]}
      />
      <div className="mb-6 flex flex-col justify-between gap-3 sm:flex-row sm:items-end">
        <div>
          <p className="mb-1 text-xs font-semibold uppercase tracking-[0.18em] text-primary">
            Guided deployment
          </p>
          <h1 className="font-display text-3xl font-extrabold text-foreground">
            Create a Server
          </h1>
          <p className="mt-1 text-sm text-muted-foreground">
            Choose a game, definition, and deployable version.
          </p>
        </div>
        <button
          type="button"
          onClick={() => navigate('/games')}
          className="self-start text-sm text-muted-foreground hover:text-foreground"
        >
          Cancel
        </button>
      </div>
      <CreateServerProgress />
      {children}
    </div>
  )
}

export function CreateServerPage() {
  return <CreateServerWizardPage route="games" />
}
