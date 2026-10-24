import type { ConfigField, SelectOption } from '../types/config-field'

export interface ConfigFieldValidation {
  invalid: boolean
  message?: string
}

const valid: ConfigFieldValidation = { invalid: false }

function invalid(message?: string): ConfigFieldValidation {
  return message ? { invalid: true, message } : { invalid: true }
}

function isOptionValue(value: unknown, options: SelectOption[] = []) {
  return options.some(
    (option) => typeof value === typeof option.value && value === option.value,
  )
}

function isEmpty(field: ConfigField): boolean {
  switch (field.type) {
    case 'text':
    case 'textarea':
      return typeof field.value === 'string' && field.value.trim() === ''
    case 'number':
      return field.value === ''
    case 'select':
    case 'radio':
    case 'autocomplete':
      return (
        field.value === '' &&
        !isOptionValue(field.value, field.options) &&
        !isOptionValue(field.value, field.options)
      )
    case 'multi-select':
    case 'multi-autocomplete':
      return Array.isArray(field.value) && field.value.length === 0
    case 'checkbox':
    case 'slider':
      return false
  }
}

export function validateConfigField(field: ConfigField): ConfigFieldValidation {
  if (isEmpty(field)) {
    return field.required ? invalid(field.requiredErrorMessage) : valid
  }

  switch (field.type) {
    case 'text':
    case 'textarea': {
      if (typeof field.value !== 'string') return invalid()
      if (field.regex) {
        try {
          const regex = new RegExp(field.regex)
          regex.lastIndex = 0
          if (!regex.test(field.value)) {
            return invalid(field.regexErrorMessage)
          }
        } catch {
          return invalid()
        }
      }
      return valid
    }
    case 'number':
    case 'slider': {
      if (typeof field.value !== 'number' || !Number.isFinite(field.value)) {
        return invalid()
      }
      if (field.min !== undefined && field.value < field.min) {
        return invalid(field.minErrorMessage)
      }
      if (field.max !== undefined && field.value > field.max) {
        return invalid(field.maxErrorMessage)
      }
      return valid
    }
    case 'checkbox':
      return typeof field.value === 'boolean' ? valid : invalid()
    case 'select':
    case 'radio':
    case 'autocomplete':
      return isOptionValue(field.value, field.options) ? valid : invalid()
    case 'multi-select':
    case 'multi-autocomplete': {
      if (!Array.isArray(field.value)) return invalid()
      const values = field.value
      const duplicate = values.some(
        (value, index) =>
          values.findIndex(
            (candidate) =>
              typeof candidate === typeof value && candidate === value,
          ) !== index,
      )
      return !duplicate &&
        values.every((value) => isOptionValue(value, field.options))
        ? valid
        : invalid()
    }
  }
}
