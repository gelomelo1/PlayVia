import type { ConfigField } from '../../types/config-field'
import type { ConfigFieldValidation } from '../../utils/config-field-validation'
import { AutocompleteField } from './AutocompleteField'
import { MultiAutocompleteField } from './MultiAutocompleteField'
import { MultiSelectField } from './MultiSelectField'

interface ConfigurationFieldProps {
  field: ConfigField
  onChange: (id: string, value: ConfigField['value']) => void
  error?: ConfigFieldValidation
}

const inputClasses =
  'w-full rounded-md border bg-secondary px-3 py-2 text-sm text-foreground placeholder:text-muted-foreground transition-colors focus:border-primary'

function optionValue(value: ConfigField['value']) {
  return typeof value === 'string' || typeof value === 'number' ? value : ''
}

export function ConfigurationField({
  field,
  onChange,
  error,
}: ConfigurationFieldProps) {
  const inputId = `config-${field.id}`
  const labelTarget =
    field.type === 'multi-autocomplete'
      ? `${inputId}-entry`
      : field.type === 'multi-select'
        ? `${inputId}-0`
        : inputId
  const valueAsText =
    typeof field.value === 'boolean'
      ? ''
      : Array.isArray(field.value)
        ? field.value.join(', ')
        : String(field.value)
  const hasError = error?.invalid === true
  const fieldInputClasses = `${inputClasses} ${
    hasError ? 'border-status-error' : 'border-border'
  }`

  const renderInput = () => {
    switch (field.type) {
      case 'text':
        return (
          <input
            id={inputId}
            type="text"
            value={valueAsText}
            onChange={(event) => onChange(field.id, event.target.value)}
            placeholder={field.placeholder}
            className={fieldInputClasses}
            aria-invalid={hasError}
          />
        )
      case 'number':
        return (
          <input
            id={inputId}
            type="number"
            value={valueAsText}
            min={field.min}
            max={field.max}
            step={field.step}
            onChange={(event) =>
              onChange(
                field.id,
                event.target.value === '' ? '' : Number(event.target.value),
              )
            }
            className={fieldInputClasses}
            aria-invalid={hasError}
          />
        )
      case 'textarea':
        return (
          <textarea
            id={inputId}
            value={valueAsText}
            onChange={(event) => onChange(field.id, event.target.value)}
            placeholder={field.placeholder}
            rows={3}
            className={`${fieldInputClasses} min-h-[80px] resize-y`}
            aria-invalid={hasError}
          />
        )
      case 'select':
        return (
          <select
            id={inputId}
            value={String(optionValue(field.value))}
            onChange={(event) => {
              const option = field.options?.find(
                (item) => String(item.value) === event.target.value,
              )
              if (option) onChange(field.id, option.value)
              else if (!field.required && event.target.value === '') {
                onChange(field.id, '')
              }
            }}
            className={`${fieldInputClasses} cursor-pointer`}
            aria-invalid={hasError}
          >
            {!field.required && (
              <option value="" className="bg-card">
                None
              </option>
            )}
            {field.options?.map((option) => (
              <option
                key={`${typeof option.value}:${option.value}`}
                value={String(option.value)}
                className="bg-card"
              >
                {option.label}
              </option>
            ))}
          </select>
        )
      case 'autocomplete':
        return (
          <AutocompleteField
            id={inputId}
            label={field.label}
            value={optionValue(field.value)}
            options={field.options ?? []}
            onChange={(value) => onChange(field.id, value)}
            placeholder={field.placeholder}
            className={fieldInputClasses}
            invalid={hasError}
          />
        )
      case 'multi-select':
        return (
          <MultiSelectField
            id={inputId}
            label={field.label}
            options={field.options ?? []}
            value={Array.isArray(field.value) ? field.value : []}
            onChange={(value) => onChange(field.id, value)}
            invalid={hasError}
          />
        )
      case 'multi-autocomplete':
        return (
          <MultiAutocompleteField
            id={inputId}
            label={field.label}
            options={field.options ?? []}
            value={Array.isArray(field.value) ? field.value : []}
            onChange={(value) => onChange(field.id, value)}
            placeholder={field.placeholder}
            invalid={hasError}
          />
        )
      case 'radio':
        return (
          <div className="flex flex-wrap gap-2" aria-invalid={hasError}>
            {field.options?.map((option) => (
              <label
                key={`${typeof option.value}:${option.value}`}
                className={`flex cursor-pointer items-center gap-2 rounded-md border px-3 py-1.5 text-sm transition-colors ${
                  field.value === option.value
                    ? 'border-primary bg-primary/10 text-primary'
                    : 'border-border bg-secondary text-secondary-foreground hover:border-primary/50'
                }`}
              >
                <input
                  type="radio"
                  name={inputId}
                  value={String(option.value)}
                  checked={field.value === option.value}
                  onChange={() => onChange(field.id, option.value)}
                  className="sr-only"
                />
                {option.label}
              </label>
            ))}
            {!field.required && field.value !== '' && (
              <button
                type="button"
                onClick={() => onChange(field.id, '')}
                className="rounded-md border border-border px-3 py-1.5 text-sm text-muted-foreground"
              >
                Clear selection
              </button>
            )}
          </div>
        )
      case 'checkbox':
        return (
          <label className="group flex w-fit cursor-pointer items-center gap-3">
            <input
              id={inputId}
              type="checkbox"
              checked={field.value === true}
              onChange={(event) => onChange(field.id, event.target.checked)}
              className="peer sr-only"
              aria-invalid={hasError}
            />
            <span
              aria-hidden="true"
              className={`relative h-5 w-10 flex-shrink-0 rounded-full border transition-colors peer-focus-visible:outline peer-focus-visible:outline-2 peer-focus-visible:outline-primary ${
                field.value === true
                  ? 'border-primary bg-primary'
                  : 'border-border bg-secondary'
              }`}
            >
              <span
                className={`absolute top-0.5 h-4 w-4 rounded-full bg-white shadow transition-transform ${
                  field.value === true ? 'translate-x-5' : 'translate-x-0.5'
                }`}
              />
            </span>
            <span
              className={`text-sm ${field.value === true ? 'text-foreground' : 'text-muted-foreground'}`}
            >
              {field.value === true ? 'Enabled' : 'Disabled'}
            </span>
          </label>
        )
      case 'slider':
        return (
          <div className="space-y-1.5">
            <div className="flex items-center justify-between">
              <span className="text-xs text-muted-foreground">
                {field.min ?? 0}
              </span>
              <span className="font-mono text-sm font-semibold text-accent">
                {String(field.value)}
              </span>
              <span className="text-xs text-muted-foreground">
                {field.max ?? 100}
              </span>
            </div>
            <input
              id={inputId}
              type="range"
              min={field.min ?? 0}
              max={field.max ?? 100}
              step={field.step ?? 1}
              value={typeof field.value === 'number' ? field.value : 0}
              onChange={(event) =>
                onChange(field.id, Number(event.target.value))
              }
              className="w-full accent-primary"
              aria-invalid={hasError}
            />
          </div>
        )
    }
  }

  return (
    <div className="space-y-1.5">
      <label
        htmlFor={labelTarget}
        className="block text-sm font-medium text-card-foreground"
      >
        {field.label}
        {field.required && (
          <span className="ml-1 text-status-error" aria-label="required">
            *
          </span>
        )}
      </label>
      {renderInput()}
      {hasError && error.message ? (
        <p className="text-xs text-status-error" role="alert">
          {error.message}
        </p>
      ) : hasError ? (
        <span
          aria-label="Input error"
          role="img"
          title="This value is invalid."
          className="inline-flex h-5 w-5 items-center justify-center rounded-full bg-status-error text-xs font-bold text-white"
        >
          !
        </span>
      ) : null}
      {field.hint && (
        <p className="text-xs text-muted-foreground">{field.hint}</p>
      )}
    </div>
  )
}

export default ConfigurationField
