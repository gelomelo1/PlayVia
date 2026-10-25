# Exceptions

Application exceptions communicate expected use-case failures to callers. For example, `GameNotFoundException` can report that a requested game does not exist.

`ServerRequestException` reports a rejected server, draft or operation request
with a kind (validation, not found, conflict, unavailable), a stable error code
and safe issues. `DeploymentException` classifies deployment-strategy failures;
its message is safe and raw runtime output only appears in the inner exception
and server logs.
