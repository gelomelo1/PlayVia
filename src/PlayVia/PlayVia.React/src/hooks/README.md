# Hooks

Keep custom React hooks here when they are reusable across features. Hooks
specific to API access belong with the API client; page-specific hooks may
stay close to their page.
`use-polling-refresh` is the reusable REST polling hook: timestamp-based
countdown, no overlapping refreshes, paused while the tab is hidden, cleaned up
on unmount. `use-create-server-submission` submits the wizard (with an
idempotency key) and saves drafts.
