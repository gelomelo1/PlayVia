# Controllers

Controllers expose HTTP endpoints and translate requests and responses to application use cases. For example, `GamesController` can accept a create-game request and return the created game.

`HealthController` exposes readiness at `/api/health` and process liveness at
`/api/health/live`.
