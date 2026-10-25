# API

`axios-client.ts` exports the shared Axios client, request/response interceptors,
and the Orval mutator. It caches an antiforgery request token and adds the
`X-CSRF-TOKEN` header to POST, PUT, PATCH, and DELETE requests, including requests
made by generated Orval mutations. `auth-client.ts` handles the first-party
registration and authentication API with HTTP-only session cookies; its CSRF
cache is invalidated after successful login/logout. `query-client.ts` defines
shared TanStack Query defaults. `generated/` contains Orval output and should not
be edited by hand.

The generated `GameSummaryDto` model and `useGetApiGames` query hook power the
homepage catalog. `GameDetailsDto` and `useGetApiGamesId` power the
`GameDetailsPage`, including its public server-definition summaries and
published-version information. Their supported game-version values are
aggregated from recognized version tags on public, published, deployable
definition versions; each server-definition summary also includes the other
tags from those versions for filtering. `ServerDefinitionDetailsDto` and the generated
`useGetApiGamesGameIdServerDefinitionsServerDefinitionId` hook power the
`ServerDefinitionDetailsPage`; the endpoint only returns definitions belonging
to the requested active game that are visible in the public catalog.

The Create Server wizard uses route-specific generated queries:
`useGetApiGamesIdCreate` loads the selected game, all selectable definitions,
published versions, and their parsed user configuration manifests;
`useGetApiGamesGameIdServerDefinitionsServerDefinitionIdCreate` loads one
definition and its selectable versions; and
`useGetApiGamesGameIdServerDefinitionsServerDefinitionIdCreateVersionId`
loads one selected version and its configuration. These responses contain the
remaining wizard data so moving between steps does not require additional
catalog requests. The plain `/create` route uses `useGetApiGames` to populate
game selection. Selectability follows the public catalog lifecycle and
artifact-backed published-version requirements.

Run `npm run generate:api` from the React project while the API is running to
generate API functions and TanStack Query hooks from
`http://localhost:8080/openapi/v1.json`. Override the spec URL with
`PLAYVIA_OPENAPI_URL` when generating against another API host. The default
Axios base URL is the same-origin root (`/`), so the generated `/api/...` paths
work through the Vite and production reverse-proxy routes.

The shared Axios client sends cookies with `withCredentials`; authentication
state is initialized from `/api/auth/me` and managed in the Zustand auth store.
Do not store the session cookie in JavaScript or add it as an Authorization
header.

`useGetApiMyServers` powers My Servers (cards, operation progress, monitoring,
uptime and aggregates) and is refreshed by `usePollingRefresh`; the start, stop
and delete mutations return an accepted operation, not a finished one.
`usePostApiMyServers` starts server creation. The `server-drafts` hooks save,
list, update, delete and launch wizard drafts.
