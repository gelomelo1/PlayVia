import type { QueryClient } from '@tanstack/react-query'
import { getGetApiMyServersQueryKey } from '../api/generated/my-servers/my-servers'

/** Generated query keys start with the request path. */
function pathOf(queryKey: readonly unknown[]) {
  return typeof queryKey[0] === 'string' ? queryKey[0] : ''
}

/**
 * True for this server's queries. Listing mods and worlds can start a
 * temporary container, so those are excluded from automatic polling.
 */
export function isServerQuery(
  serverId: string,
  queryKey: readonly unknown[],
  includeContent = true,
) {
  const path = pathOf(queryKey)
  if (!path.startsWith(`/api/my-servers/${serverId}/`)) return false
  return includeContent || !(path.endsWith('/mods') || path.endsWith('/worlds'))
}

/** Marks every query of a server (and the My Servers list) as stale. */
export function invalidateServerQueries(
  queryClient: QueryClient,
  serverId: string,
) {
  return Promise.all([
    queryClient.invalidateQueries({
      predicate: (query) => isServerQuery(serverId, query.queryKey),
    }),
    queryClient.invalidateQueries({ queryKey: getGetApiMyServersQueryKey() }),
  ])
}
