# Validations

Validate application inputs and use-case requirements here. For example, a create-game validator can require a non-empty game name in `CreateGameDto`. `VersionUploadRequestValidator` checks upload requests and `PlayViaTokenSyntax` is the single definition of the `{{playvia.identifier}}` token grammar; the manifest parser requires field IDs to satisfy that token-name grammar.

`ServerRequestValidator` performs structural checks of server and draft requests
(name, configuration size, hosting mode, idempotency key).
