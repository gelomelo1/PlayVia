# Utilities

Keep reusable utility functions grouped by purpose here. Put related
operations that manipulate the same kind of data in one module (for example,
date-related helpers in `dateUtils`). `config-field-validation.ts` applies
required, regex, numeric range, and option-selection rules to wizard fields.
`format.ts` formats durations, byte sizes and dates; `api-problem.ts` extracts
safe problem details (`errorCode`, `detail`, `issues`) from failed API requests
and creates idempotency keys.
