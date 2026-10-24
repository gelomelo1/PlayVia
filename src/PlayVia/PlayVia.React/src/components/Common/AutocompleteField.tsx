import type { ConfigOptionValue, SelectOption } from '../../types/config-field'

interface AutocompleteFieldProps {
  id: string
  label: string
  value: ConfigOptionValue
  options: SelectOption[]
  onChange: (value: ConfigOptionValue) => void
  placeholder?: string
  className?: string
  invalid?: boolean
}

export function AutocompleteField({
  id,
  label,
  value,
  options,
  onChange,
  placeholder,
  className = '',
  invalid = false,
}: AutocompleteFieldProps) {
  const selected = options.find(
    (option) => typeof option.value === typeof value && option.value === value,
  )
  const listId = `${id}-options`

  return (
    <>
      <input
        id={id}
        type="text"
        role="combobox"
        aria-label={label}
        aria-autocomplete="list"
        aria-invalid={invalid}
        aria-controls={listId}
        list={listId}
        value={selected?.label ?? String(value)}
        onChange={(event) => {
          const typed = event.target.value
          const option = options.find(
            (candidate) =>
              candidate.label === typed || String(candidate.value) === typed,
          )
          onChange(option?.value ?? typed)
        }}
        placeholder={placeholder}
        className={className}
      />
      <datalist id={listId}>
        {options.map((option) => (
          <option
            key={`${typeof option.value}:${option.value}`}
            value={option.label}
          />
        ))}
      </datalist>
    </>
  )
}
