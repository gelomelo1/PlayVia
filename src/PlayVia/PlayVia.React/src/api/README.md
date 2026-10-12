# API

`axios-client.ts` exports the shared Axios client, request/response interceptors,
`setAccessToken`, and the Orval mutator. `query-client.ts` defines the shared
TanStack Query defaults. `generated/` contains Orval output and should not be
edited by hand.

Run `npm run generate:api` from the React project while the API is running to
generate API functions and TanStack Query hooks from
`http://localhost:8080/openapi/v1.json`. Override the spec URL with
`PLAYVIA_OPENAPI_URL` when generating against another API host. The default
Axios base URL is the same-origin root (`/`), so the generated `/api/...` paths
work through the Vite and production reverse-proxy routes.

Set the access token with `setAccessToken(token)` after authentication; pass
`null` to clear it. The request interceptor adds `Authorization: Bearer ...`
only when a token is present.
