import { QueryClient, QueryObserver } from '@tanstack/react-query'
import { describe, expect, it } from 'vitest'
import {
  invalidateServerQueries,
  isServerQuery,
  refreshServerQueries,
} from './server-queries'

const id = '0199ef20-0000-7000-8000-000000000001'

describe('server queries', () => {
  it('matches only the server and can leave content listings out of polling', () => {
    expect(isServerQuery(id, [`/api/my-servers/${id}/details`])).toBe(true)
    expect(isServerQuery(id, [`/api/my-servers/${id}/mods`], false)).toBe(false)
    expect(isServerQuery(id, [`/api/my-servers/${id}/worlds`])).toBe(true)
    expect(isServerQuery(id, ['/api/my-servers/other/details'])).toBe(false)
  })

  it('keeps files and the MOTD, which run container commands, out of polling', () => {
    for (const path of ['files', 'files/text', 'motd']) {
      expect(isServerQuery(id, [`/api/my-servers/${id}/${path}`], false)).toBe(
        false,
      )
      expect(isServerQuery(id, [`/api/my-servers/${id}/${path}`])).toBe(true)
    }
    expect(isServerQuery(id, [`/api/my-servers/${id}/statistics`], false)).toBe(
      true,
    )
  })

  it('invalidates the server and the My Servers list after a mutation', async () => {
    const client = new QueryClient()
    client.setQueryData([`/api/my-servers/${id}/details`], {})
    client.setQueryData([`/api/my-servers/${id}/mods`], {})
    client.setQueryData(['/api/my-servers'], {})
    client.setQueryData(['/api/games'], {})

    await invalidateServerQueries(client, id)

    const stale = client
      .getQueryCache()
      .getAll()
      .filter((query) => query.state.isInvalidated)
      .map((query) => query.queryKey[0])
    expect(stale.sort()).toEqual(
      [
        '/api/my-servers',
        `/api/my-servers/${id}/details`,
        `/api/my-servers/${id}/mods`,
      ].sort(),
    )
  })

  it('joins a request that is still running instead of aborting it', async () => {
    const client = new QueryClient()
    const aborted: boolean[] = []
    let calls = 0
    const observer = new QueryObserver(client, {
      queryKey: [`/api/my-servers/${id}/statistics`],
      // Like the generated hooks, the request receives the abort signal.
      queryFn: ({ signal }) =>
        new Promise((resolve) => {
          calls += 1
          signal.addEventListener('abort', () => aborted.push(true))
          setTimeout(() => resolve(calls), 20)
        }),
    })
    const unsubscribe = observer.subscribe(() => {})
    await new Promise((resolve) => setTimeout(resolve, 40))

    // A refetch is running when the polling refresh comes due.
    void observer.refetch()
    await refreshServerQueries(client, id)

    expect(aborted).toEqual([])
    expect(calls).toBe(2)
    unsubscribe()
  })
})
