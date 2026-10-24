import type { ConfigOptionValue, SelectOption } from '../../types/config-field'

interface MultiSelectFieldProps {
  id: string
  label: string
  options: SelectOption[]
  value: ConfigOptionValue[]
  onChange: (value: ConfigOptionValue[]) => void
  invalid?: boolean
}

export function MultiSelectField({
  id,
  label,
  options,
  value,
  onChange,
  invalid = false,
}: MultiSelectFieldProps) {
  return (
    <fieldset
      aria-invalid={invalid}
      className="space-y-2 rounded-md border border-border bg-secondary/40 p-3"
    >
      <legend className="sr-only">{label}</legend>
      {options.map((option, index) => {
        const checked = value.some(
          (selected) =>
            typeof selected === typeof option.value &&
            selected === option.value,
        )
        return (
          <label
            key={`${typeof option.value}:${option.value}`}
            className="flex cursor-pointer items-center gap-2 text-sm text-foreground"
          >
            <input
              id={`${id}-${index}`}
              type="checkbox"
              checked={checked}
              onChange={() =>
                onChange(
                  checked
                    ? value.filter(
                        (selected) =>
                          !(
                            typeof selected === typeof option.value &&
                            selected === option.value
                          ),
                      )
                    : [...value, option.value],
                )
              }
              className="h-4 w-4 accent-primary"
            />
            {option.label}
          </label>
        )
      })}
    </fieldset>
  )
}
