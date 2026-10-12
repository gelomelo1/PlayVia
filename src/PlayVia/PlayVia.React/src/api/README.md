# API

`axios-client.ts` exports the shared Axios client, request/response interceptors,
and the Orval mutator. `auth-client.ts` handles first-party authentication with
HTTP-only session cookies and obtains an antiforgery token before each
state-changing auth request. `query-client.ts` defines the shared TanStack Query
defaults. `generated/` contains Orval output and should not be edited by hand.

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
