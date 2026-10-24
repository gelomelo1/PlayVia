import { useState, type KeyboardEvent } from 'react'
import type { ConfigOptionValue, SelectOption } from '../../types/config-field'
import { AutocompleteField } from './AutocompleteField'

interface MultiAutocompleteFieldProps {
  id: string
  label: string
  value: ConfigOptionValue[]
  options: SelectOption[]
  onChange: (value: ConfigOptionValue[]) => void
  placeholder?: string
  invalid?: boolean
}

export function MultiAutocompleteField({
  id,
  label,
  value,
  options,
  onChange,
  placeholder,
  invalid = false,
}: MultiAutocompleteFieldProps) {
  const [inputValue, setInputValue] = useState<ConfigOptionValue>('')

  const addValue = (candidate: ConfigOptionValue) => {
    if (candidate === '') return
    const option = options.find(
      (item) =>
        typeof item.value === typeof candidate && item.value === candidate,
    )
    const normalized = option?.value ?? candidate
    if (
      !value.some(
        (item) => typeof item === typeof normalized && item === normalized,
      )
    ) {
      onChange([...value, normalized])
    }
    setInputValue('')
  }

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Enter') {
      event.preventDefault()
      addValue(inputValue)
    }
  }

  return (
    <div className="space-y-2">
      <div className="flex flex-wrap gap-1.5">
        {value.map((item, index) => {
          const option = options.find(
            (candidate) =>
              typeof candidate.value === typeof item &&
              candidate.value === item,
          )
          return (
            <span
              key={`${typeof item}:${item}:${index}`}
              className="inline-flex items-center gap-1 rounded-full bg-primary/10 px-2.5 py-1 text-xs text-primary"
            >
              {option?.label ?? String(item)}
              <button
                type="button"
                aria-label={`Remove ${option?.label ?? String(item)}`}
                onClick={() => onChange(value.filter((_, i) => i !== index))}
                className="font-bold hover:text-foreground"
              >
                ×
              </button>
            </span>
          )
        })}
      </div>
      <div onKeyDown={onKeyDown}>
        <AutocompleteField
          id={`${id}-entry`}
          label={label}
          value={inputValue}
          options={options}
          onChange={setInputValue}
          placeholder={placeholder ?? 'Type or select an option'}
          className="w-full rounded-md border border-border bg-secondary px-3 py-2 text-sm text-foreground placeholder:text-muted-foreground"
          invalid={invalid}
        />
      </div>
      <button
        type="button"
        onClick={() => addValue(inputValue)}
        disabled={inputValue === ''}
        className="text-xs font-medium text-primary disabled:cursor-not-allowed disabled:opacity-50"
      >
        Add option
      </button>
    </div>
  )
}
