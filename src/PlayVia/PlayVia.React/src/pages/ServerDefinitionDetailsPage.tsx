import { useEffect } from 'react'
import { isAxiosError } from 'axios'
import { useLocation, useNavigate, useParams } from 'react-router'
import { useGetApiGamesGameIdServerDefinitionsServerDefinitionId } from '../api/generated/server-definition/server-definition'
import Breadcrumbs from '../components/Common/Breadcrumbs'
import { NotFoundMessage } from '../components/Common/NotFoundMessage'
import { BeforeYouDeploySection } from '../components/ServerDefinitionDetails/BeforeYouDeploySection'
import { ServerDefinitionDescriptionSection } from '../components/ServerDefinitionDetails/ServerDefinitionDescriptionSection'
import { ServerDefinitionDetailsSkeleton } from '../components/ServerDefinitionDetails/ServerDefinitionDetailsSkeleton'
import { ServerDefinitionVersionsSection } from '../components/ServerDefinitionDetails/ServerDefinitonVersionsSection'
import { UUID_PATTERN } from '../constants/guid-regex'

export function ServerDefinitionDetailsPage() {
  const { serverDefinitionId, gameId } = useParams<{
    gameId: string
    serverDefinitionId: string
  }>()
  const navigate = useNavigate()
  const validServerDefinitionId =
    serverDefinitionId !== undefined && UUID_PATTERN.test(serverDefinitionId)
  const validGameId = gameId !== undefined && UUID_PATTERN.test(gameId)
  const {
    data: serverDefinition,
    error,
    isPending,
    isError,
    isFetching,
    refetch,
  } = useGetApiGamesGameIdServerDefinitionsServerDefinitionId(
    gameId ?? '',
    serverDefinitionId ?? '',
    { query: { enabled: validServerDefinitionId && validGameId } },
  )

  // Links to one version (#version-<id>) scroll to it once the versions render.
  const { hash } = useLocation()
  useEffect(() => {
    if (serverDefinition && hash.startsWith('#version-')) {
      document.getElementById(hash.slice(1))?.scrollIntoView({ block: 'start' })
    }
  }, [hash, serverDefinition])

  const handleNavigateToGameDetails = () => navigate(`/games/${gameId}`)
  const handleNavigateToGames = () => navigate('/games')

  if (!validGameId) {
    return (
      <NotFoundMessage
        title="Game not found"
        message="The game address is invalid."
        onBack={handleNavigateToGames}
      />
    )
  }

  if (!validServerDefinitionId) {
    return (
      <NotFoundMessage
        title="Server definition not found"
        message="The server definition address is invalid."
        onBack={handleNavigateToGameDetails}
      />
    )
  }

  if (isPending) {
    return <ServerDefinitionDetailsSkeleton />
  }

  if (isError) {
    if (isAxiosError(error) && error.response?.status === 404) {
      return (
        <NotFoundMessage
          title="Server definition not found"
          message="This server definition is unavailable or is no longer in the active catalog."
          onBack={handleNavigateToGameDetails}
        />
      )
    }

    return (
      <NotFoundMessage
        title="Unable to load server definition"
        message="There was a problem retrieving this server definition's details."
        onBack={handleNavigateToGameDetails}
        onRetry={() => void refetch()}
        retrying={isFetching}
      />
    )
  }

  if (!serverDefinition) {
    return (
      <NotFoundMessage
        title="Server definition not found"
        message="This server definition is unavailable or is no longer in the active catalog."
        onBack={handleNavigateToGameDetails}
      />
    )
  }

  return (
    <div className="flex-1 max-w-screen-xl mx-auto w-full px-4 sm:px-6 py-6">
      <Breadcrumbs
        items={[
          { label: 'Games', onClick: handleNavigateToGames },
          {
            label: serverDefinition.game.name || 'Game details',
            onClick: handleNavigateToGameDetails,
          },
          { label: 'Server Definitions', onClick: handleNavigateToGameDetails },
          { label: serverDefinition.name },
        ]}
      />
      <ServerDefinitionDescriptionSection serverDefinition={serverDefinition} />
      <div className="grid grid-cols-1 lg:grid-cols-[1fr_20rem] gap-6 items-start">
        <ServerDefinitionVersionsSection serverDefinition={serverDefinition} />
        <BeforeYouDeploySection serverDefinition={serverDefinition} />
      </div>
    </div>
  )
}
