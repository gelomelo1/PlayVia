export type ConfigFieldType =
  | 'text'
  | 'number'
  | 'checkbox'
  | 'select'
  | 'radio'
  | 'slider'
  | 'textarea'
  | 'multi-select'
  | 'autocomplete'
  | 'multi-autocomplete'

export type ConfigOptionValue = string | number
export type ConfigFieldValue =
  ConfigOptionValue | boolean | '' | ConfigOptionValue[]

export interface SelectOption {
  label: string
  value: ConfigOptionValue
}

export interface ConfigField {
  id: string
  label: string
  type: ConfigFieldType
  value: ConfigFieldValue
  required: boolean
  section: string
  placeholder?: string
  options?: SelectOption[]
  min?: number
  max?: number
  step?: number
  hint?: string
  regex?: string
  regexErrorMessage?: string
  minErrorMessage?: string
  maxErrorMessage?: string
  requiredErrorMessage?: string
}
