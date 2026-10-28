import { QueryClient } from '@tanstack/react-query'
import { describe, expect, it } from 'vitest'
import { invalidateServerQueries, isServerQuery } from './server-queries'

const id = '0199ef20-0000-7000-8000-000000000001'

describe('server queries', () => {
  it('matches only the server and can leave content listings out of polling', () => {
    expect(isServerQuery(id, [`/api/my-servers/${id}/details`])).toBe(true)
    expect(isServerQuery(id, [`/api/my-servers/${id}/mods`], false)).toBe(false)
    expect(isServerQuery(id, [`/api/my-servers/${id}/worlds`])).toBe(true)
    expect(isServerQuery(id, ['/api/my-servers/other/details'])).toBe(false)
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
})
