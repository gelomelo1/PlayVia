import { isAxiosError } from 'axios'
import type { ServerIssue } from '../api/generated/models'

export interface ApiProblem {
  /** Whether the API answered; false means the outcome is unknown. */
  hasResponse: boolean
  status?: number
  errorCode?: string
  message: string
  issues: ServerIssue[]
}

function isIssue(value: unknown): value is ServerIssue {
  return (
    typeof value === 'object' &&
    value !== null &&
    typeof (value as ServerIssue).code === 'string' &&
    typeof (value as ServerIssue).message === 'string'
  )
}

/** Safe, user-facing details of a failed API request (problem details). */
export function getApiProblem(error: unknown, fallback: string): ApiProblem {
  if (!isAxiosError(error)) {
    return { hasResponse: false, message: fallback, issues: [] }
  }

  if (!error.response) {
    return {
      hasResponse: false,
      message:
        'PlayVia could not be reached. Check your connection and try again.',
      issues: [],
    }
  }

  const data: unknown = error.response.data
  const body =
    typeof data === 'object' && data !== null
      ? (data as Record<string, unknown>)
      : {}
  return {
    hasResponse: true,
    status: error.response.status,
    errorCode: typeof body.errorCode === 'string' ? body.errorCode : undefined,
    message: typeof body.detail === 'string' ? body.detail : fallback,
    issues: Array.isArray(body.issues) ? body.issues.filter(isIssue) : [],
  }
}

export function createIdempotencyKey() {
  return typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 12)}`
}
