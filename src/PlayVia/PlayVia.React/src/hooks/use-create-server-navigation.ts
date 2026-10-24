import { useNavigate } from 'react-router'
import { useRequireLogin } from './use-require-login'

export interface CreateServerSelection {
  gameId?: string
  serverDefinitionId?: string
  serverDefinitionGameId?: string
  versionId?: string
}

export function getCreateServerPath({
  gameId,
  serverDefinitionId,
  serverDefinitionGameId,
  versionId,
}: CreateServerSelection = {}) {
  const selectedGameId = gameId ?? serverDefinitionGameId
  if (!selectedGameId) {
    return '/create'
  }

  const gamePath = `/games/${selectedGameId}/create`
  if (!serverDefinitionId) {
    return gamePath
  }

  const definitionPath = `/games/${selectedGameId}/server-definitions/${serverDefinitionId}/create`
  return versionId ? `${definitionPath}/${versionId}` : definitionPath
}

export function useCreateServerNavigation() {
  const navigate = useNavigate()
  const requireLogin = useRequireLogin()

  return (selection: CreateServerSelection = {}) => {
    const destination = getCreateServerPath(selection)
    if (requireLogin(destination)) {
      navigate(destination)
    }
  }
}
