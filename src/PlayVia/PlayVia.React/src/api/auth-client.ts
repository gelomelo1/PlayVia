import axios from 'axios'
import { apiClient } from './axios-client'
import type {
  AuthMessageResponse,
  AuthenticatedUser,
  LoginRequest,
  RegisterRequest,
  ValidationProblemDetails,
} from '../types/auth'

interface CsrfTokenResponse {
  token: string
}

async function getCsrfToken() {
  const { data } = await apiClient.get<CsrfTokenResponse>('/api/auth/csrf')
  return data.token
}

async function postWithCsrf<TResponse, TBody>(
  url: string,
  body: TBody,
): Promise<TResponse> {
  const token = await getCsrfToken()
  const { data } = await apiClient.post<TResponse>(url, body, {
    headers: { 'X-CSRF-TOKEN': token },
  })
  return data
}

export async function getCurrentUser() {
  const { data } = await apiClient.get<AuthenticatedUser>('/api/auth/me')
  return data
}

export function login(request: LoginRequest) {
  return postWithCsrf<AuthenticatedUser, LoginRequest>(
    '/api/auth/login',
    request,
  )
}

export function register(request: RegisterRequest) {
  return postWithCsrf<AuthMessageResponse, RegisterRequest>(
    '/api/auth/register',
    request,
  )
}

export async function logout() {
  const token = await getCsrfToken()
  await apiClient.post('/api/auth/logout', undefined, {
    headers: { 'X-CSRF-TOKEN': token },
  })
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
