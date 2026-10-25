import { useEffect, useState } from 'react'
import { useForm, useWatch } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { getAuthErrorMessages, resetPassword } from '../api/auth-client'
import { AuthPageFrame } from '../components/Common/AuthPageFrame'

interface ResetPasswordLink {
  userId: string
  token: string
}

interface ResetPasswordValues {
  password: string
  confirmPassword: string
}

const userIdKey = 'playvia-password-reset-user-id'
const tokenKey = 'playvia-password-reset-token'
const passwordPattern =
  /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).{12,128}$/

function readResetLink(): ResetPasswordLink | null {
  const fragment = new URLSearchParams(window.location.hash.slice(1))
  const userId = fragment.get('userId')
  const token = fragment.get('token')
  if (userId && token) {
    sessionStorage.setItem(userIdKey, userId)
    sessionStorage.setItem(tokenKey, token)
    return { userId, token }
  }

  const storedUserId = sessionStorage.getItem(userIdKey)
  const storedToken = sessionStorage.getItem(tokenKey)
  return storedUserId && storedToken
    ? { userId: storedUserId, token: storedToken }
    : null
}

function clearResetLink() {
  sessionStorage.removeItem(userIdKey)
  sessionStorage.removeItem(tokenKey)
}

export function ResetPasswordPage() {
  const navigate = useNavigate()
  const [resetLink] = useState(readResetLink)
  const [submitErrors, setSubmitErrors] = useState<string[]>([])
  const {
    register,
    handleSubmit,
    control,
    formState: { errors, isSubmitting },
  } = useForm<ResetPasswordValues>()
  const password = useWatch({ control, name: 'password' }) ?? ''

  useEffect(() => {
    if (window.location.hash) {
      window.history.replaceState(
        null,
        '',
        `${window.location.pathname}${window.location.search}`,
      )
    }
  }, [])

  const onSubmit = async (values: ResetPasswordValues) => {
    if (!resetLink) return
    setSubmitErrors([])
    try {
      await resetPassword({
        ...resetLink,
        password: values.password,
      })
      clearResetLink()
      navigate('/login', { state: { passwordResetSuccess: true } })
    } catch (error) {
      setSubmitErrors(
        getAuthErrorMessages(
          error,
          'We could not reset your password. The link may be invalid or expired.',
        ),
      )
    }
  }

  return (
    <AuthPageFrame
      title="Reset your password"
      description="Choose a new password for your PlayVia account."
    >
      {!resetLink ? (
        <div className="space-y-4 text-center">
          <p role="alert" className="text-sm text-status-error">
            This password reset link is missing or no longer available.
          </p>
          <Link
            to="/forgot-password"
            className="inline-block font-semibold text-accent hover:text-foreground"
          >
            Request a new link
          </Link>
        </div>
      ) : (
        <form
          onSubmit={handleSubmit(onSubmit)}
          className="space-y-4"
          noValidate
        >
          {submitErrors.length > 0 && (
            <div
              role="alert"
              className="rounded-md border border-status-error/30 bg-status-error/10 px-4 py-3 text-sm text-status-error"
            >
              {submitErrors.map((error) => (
                <p key={error}>{error}</p>
              ))}
            </div>
          )}
          <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
            New password
            <input
              type="password"
              autoComplete="new-password"
              aria-invalid={Boolean(errors.password)}
              className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground placeholder:text-muted-foreground"
              {...register('password', {
                required: 'Enter a new password.',
                pattern: {
                  value: passwordPattern,
                  message:
                    'Use 12-128 characters with lowercase, uppercase, a number, and a special character.',
                },
              })}
            />
            {errors.password && (
              <span className="block text-xs text-status-error">
                {errors.password.message}
              </span>
            )}
          </label>
          <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
            Confirm new password
            <input
              type="password"
              autoComplete="new-password"
              aria-invalid={Boolean(errors.confirmPassword)}
              className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground placeholder:text-muted-foreground"
              {...register('confirmPassword', {
                required: 'Confirm your new password.',
                validate: (value) =>
                  value === password || 'The passwords do not match.',
              })}
            />
            {errors.confirmPassword && (
              <span className="block text-xs text-status-error">
                {errors.confirmPassword.message}
              </span>
            )}
          </label>
          <button
            type="submit"
            disabled={isSubmitting}
            className="w-full rounded-md bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground shadow-lg shadow-primary/20 hover:bg-primary/90 disabled:cursor-wait disabled:opacity-60"
          >
            {isSubmitting ? 'Resetting password…' : 'Reset password'}
          </button>
        </form>
      )}
    </AuthPageFrame>
  )
}
