import type { QueryClient } from '@tanstack/react-query'
import { getGetApiMyServersQueryKey } from '../api/generated/my-servers/my-servers'

/** Generated query keys start with the request path. */
function pathOf(queryKey: readonly unknown[]) {
  return typeof queryKey[0] === 'string' ? queryKey[0] : ''
}

/**
 * True for this server's queries. Listing mods and worlds can start a
 * temporary container, and the server log has its own reload button and a
 * live stream in the console, so those are excluded from automatic polling.
 */
export function isServerQuery(
  serverId: string,
  queryKey: readonly unknown[],
  includeContent = true,
) {
  const path = pathOf(queryKey)
  if (!path.startsWith(`/api/my-servers/${serverId}/`)) return false
  return (
    includeContent ||
    !['/mods', '/worlds', '/logs'].some((suffix) => path.endsWith(suffix))
  )
}

/**
 * Marks every query of a server (and the My Servers list) as stale. A request
 * that is still running is not aborted and restarted: listing mods or worlds
 * may run a temporary container, and aborting it only wastes that work.
 */
export function invalidateServerQueries(
  queryClient: QueryClient,
  serverId: string,
) {
  return Promise.all([
    queryClient.invalidateQueries(
      { predicate: (query) => isServerQuery(serverId, query.queryKey) },
      { cancelRefetch: false },
    ),
    queryClient.invalidateQueries(
      { queryKey: getGetApiMyServersQueryKey() },
      { cancelRefetch: false },
    ),
  ])
}
