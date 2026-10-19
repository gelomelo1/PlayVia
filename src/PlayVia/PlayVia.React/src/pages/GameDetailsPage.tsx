import { isAxiosError } from 'axios'
import { useNavigate, useParams } from 'react-router'
import { useGetApiGamesId } from '../api/generated/game/game'
import Breadcrumbs from '../components/Common/Breadcrumbs'
import { DeploymentTemplatesSection } from '../components/GameDetails/DeploymentTemplatesSection'
import { GameDescriptionSection } from '../components/GameDetails/GameDescriptionSection'
import { GameDetailsSkeleton } from '../components/GameDetails/GameDetailsSkeleton'
import { UUID_PATTERN } from '../constants/guid-regex'
import { NotFoundMessage } from '../components/Common/NotFoundMessage'

export function GameDetailsPage() {
  const { gameId } = useParams<{ gameId: string }>()
  const navigate = useNavigate()
  const validGameId = gameId !== undefined && UUID_PATTERN.test(gameId)
  const {
    data: game,
    error,
    isPending,
    isError,
    isFetching,
    refetch,
  } = useGetApiGamesId(gameId ?? '', {
    query: { enabled: validGameId },
  })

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

  if (isPending) {
    return <GameDetailsSkeleton />
  }

  if (isError) {
    if (isAxiosError(error) && error.response?.status === 404) {
      return (
        <NotFoundMessage
          title="Game not found"
          message="This game is unavailable or is no longer in the active catalog."
          onBack={handleNavigateToGames}
        />
      )
    }

    return (
      <NotFoundMessage
        title="Unable to load game"
        message="There was a problem retrieving this game's details."
        onBack={handleNavigateToGames}
        onRetry={() => void refetch()}
        retrying={isFetching}
      />
    )
  }

  if (!game) {
    return (
      <NotFoundMessage
        title="Game not found"
        message="This game is unavailable or is no longer in the active catalog."
        onBack={handleNavigateToGames}
      />
    )
  }

  return (
    <div className="flex-1 max-w-screen-xl mx-auto w-full px-4 sm:px-6 py-6">
      <Breadcrumbs
        items={[
          { label: 'Games', onClick: handleNavigateToGames },
          { label: game.name || 'Game details' },
        ]}
      />
      <GameDescriptionSection game={game} />
      <DeploymentTemplatesSection
        game={game}
        definitions={game.serverDefinitions ?? []}
      />
    </div>
  )
}
