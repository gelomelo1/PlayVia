# Common components

Keep reusable, page-independent React components here. `ConfigurationField`
composes shared configuration inputs, including `MultiSelectField`,
`AutocompleteField`, and `MultiAutocompleteField`. `ConfigurationField` shows
required indicators, validation messages, and optional selection controls.
Prefer composing these components in page-specific folders under `components` rather than duplicating
shared UI.
`StatusBadge` shows the backend's lifecycle status, `HostingModeBadge` a hosting
mode, `RefreshButton` a manual refresh with its countdown, and `InlineAlert`
non-disruptive notices and errors.
