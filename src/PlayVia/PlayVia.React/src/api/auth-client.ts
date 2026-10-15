import axios from 'axios'
import { apiClient, invalidateCsrfToken } from './axios-client'
import type {
  AuthMessageResponse,
  AuthenticatedUser,
  LoginRequest,
  RegistrationVerificationResponse,
  ValidationProblemDetails,
} from '../types/auth'

export async function getCurrentUser() {
  const { data } = await apiClient.get<AuthenticatedUser>('/api/auth/me')
  return data
}

export async function login(request: LoginRequest) {
  const { data } = await apiClient.post<AuthenticatedUser>(
    '/api/auth/login',
    request,
  )
  invalidateCsrfToken()
  return data
}

export async function requestPasswordReset(email: string) {
  const { data } = await apiClient.post<AuthMessageResponse>(
    '/api/auth/password/forgot',
    { email },
  )
  return data
}

export async function resetPassword(request: {
  userId: string
  token: string
  password: string
}) {
  const { data } = await apiClient.post<AuthMessageResponse>(
    '/api/auth/password/reset',
    request,
  )
  return data
}

export async function startRegistration(email: string) {
  const { data } = await apiClient.post<AuthMessageResponse>(
    '/api/auth/registration/start',
    { email },
  )
  return data
}

export async function resendRegistration(email: string) {
  const { data } = await apiClient.post<AuthMessageResponse>(
    '/api/auth/registration/resend',
    { email },
  )
  return data
}

export async function verifyRegistration(
  registrationId: string,
  token: string,
) {
  const { data } = await apiClient.post<RegistrationVerificationResponse>(
    '/api/auth/registration/verify',
    { registrationId, token },
  )
  return data
}

export async function completeRegistration(request: {
  registrationId: string
  token: string
  displayName: string
  password: string
}) {
  const { data } = await apiClient.post<AuthMessageResponse>(
    '/api/auth/registration/complete',
    request,
  )
  return data
}

export async function checkDisplayNameAvailability(
  displayName: string,
  signal?: AbortSignal,
) {
  const { data } = await apiClient.get<{
    isValid: boolean
    isAvailable: boolean
    message: string | null
  }>('/api/auth/display-name/availability', {
    params: { displayName },
    signal,
  })
  return data
}

export async function logout() {
  await apiClient.post('/api/auth/logout')
  invalidateCsrfToken()
}

export function getAuthErrorMessages(error: unknown, fallback: string) {
  if (!axios.isAxiosError<ValidationProblemDetails>(error)) {
    return [fallback]
  }

  const response = error.response
  if (!response) {
    return [
      'Unable to connect to PlayVia. Check your connection and try again.',
    ]
  }

  const validationErrors = response.data?.errors
  if (validationErrors) {
    const messages = Object.values(validationErrors).flat()
    if (messages.length > 0) {
      return messages
    }
  }

  const data = response.data
  if (data?.detail) {
    return [data.detail]
  }

  if (data?.title) {
    return [data.title]
  }

  if (response.status === 401) {
    return [
      'The email or password is invalid, or the email address is not confirmed.',
    ]
  }

  return [fallback]
}
