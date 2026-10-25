# Context and shared state

Keep cross-cutting client state and provider wrappers here, including Zustand
stores and their initialization providers. The Create Server wizard context
validates all manifest fields before allowing hosting or review navigation. Do
not put ordinary page-specific state here.
`preferences-store` persists browser-local preferences such as the My Servers
refresh interval (30 seconds by default). The wizard context also tracks the
draft being edited and restores a draft's values over the version defaults.
