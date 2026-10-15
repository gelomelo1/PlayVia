export interface AuthenticatedUser {
  id: string
  email: string
  displayName: string
  createdAt: string
}

export interface LoginRequest {
  email: string
  password: string
}

export interface AuthMessageResponse {
  message: string
}

export interface RegistrationVerificationResponse {
  isValid: boolean
  status: string | null
}

export interface ValidationProblemDetails {
  title?: string
  detail?: string
  errors?: Record<string, string[]>
}
