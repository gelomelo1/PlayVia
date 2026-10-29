# Controllers

Controllers expose HTTP endpoints and translate requests and responses to application use cases. For example, `GamesController` can accept a create-game request and return the created game.

`HealthController` exposes readiness at `/api/health` and process liveness at
`/api/health/live`.

`MyServersController` (`/api/my-servers`) returns the signed-in user's server
cards with persisted operation progress, monitoring snapshots, backend-calculated
uptime and aggregates, and accepts create, start, stop and delete requests with
`202 Accepted` and the started operation. `ServerDraftsController`
(`/api/my-servers/drafts`) saves, lists, updates, deletes and launches Create
Server drafts. Rejections are problem details with a stable `errorCode` and safe
`issues` (see `Middleware/ServerRequestExceptionHandler`).

`ServerManagementController` and `ServerAdministrationController`
(`/api/my-servers/{id}/…`) serve the server details page.
`ServerSessionsController` accepts the WebSocket sessions of the container
command line (`terminal/session`) and the game console (`console/session`); it
is excluded from OpenAPI, and the frame schemas are published as components.
The socket handling is in `Api/Realtime`.
