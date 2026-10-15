import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, useLocation } from 'react-router'
import { getAuthErrorMessages, requestPasswordReset } from '../api/auth-client'
import { AuthPageFrame } from '../components/Common/AuthPageFrame'

interface ForgotPasswordValues {
  email: string
}

export function ForgotPasswordPage() {
  const location = useLocation()
  const initialEmail =
    typeof location.state?.email === 'string' ? location.state.email : ''
  const [message, setMessage] = useState<string | null>(null)
  const [errors, setErrors] = useState<string[]>([])
  const {
    register,
    handleSubmit,
    formState: { errors: formErrors, isSubmitting },
  } = useForm<ForgotPasswordValues>({
    defaultValues: { email: initialEmail },
  })

  const onSubmit = async ({ email }: ForgotPasswordValues) => {
    setErrors([])
    setMessage(null)
    try {
      const response = await requestPasswordReset(email.trim())
      setMessage(response.message)
    } catch (error) {
      setErrors(
        getAuthErrorMessages(
          error,
          'We could not process that request. Please try again shortly.',
        ),
      )
    }
  }

  return (
    <AuthPageFrame
      title="Forgot password?"
      description="Enter the email address associated with your account and we’ll send a reset link if it exists."
    >
      <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
        {message && (
          <p
            role="status"
            className="rounded-md border border-status-running/30 bg-status-running/10 px-4 py-3 text-sm text-secondary-foreground"
          >
            {message}
          </p>
        )}
        {errors.length > 0 && (
          <div
            role="alert"
            className="rounded-md border border-status-error/30 bg-status-error/10 px-4 py-3 text-sm text-status-error"
          >
            {errors.map((error) => (
              <p key={error}>{error}</p>
            ))}
          </div>
        )}
        <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
          Email address
          <input
            type="email"
            autoComplete="email"
            maxLength={256}
            aria-invalid={Boolean(formErrors.email)}
            className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground placeholder:text-muted-foreground"
            placeholder="you@example.com"
            {...register('email', {
              required: 'Enter your email address.',
              maxLength: {
                value: 256,
                message: 'Email addresses must be 256 characters or fewer.',
              },
              pattern: {
                value: /^[^\s@]+@[^\s@]+\.[^\s@]+$/,
                message: 'Enter a valid email address.',
              },
            })}
          />
          {formErrors.email && (
            <span className="block text-xs text-status-error">
              {formErrors.email.message}
            </span>
          )}
        </label>
        <button
          type="submit"
          disabled={isSubmitting}
          className="w-full rounded-md bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground shadow-lg shadow-primary/20 hover:bg-primary/90 disabled:cursor-wait disabled:opacity-60"
        >
          {isSubmitting ? 'Sending link…' : 'Send reset link'}
        </button>
        <p className="text-center text-sm text-muted-foreground">
          Remember your password?{' '}
          <Link
            to="/login"
            className="font-semibold text-accent hover:text-foreground"
          >
            Log in
          </Link>
        </p>
      </form>
    </AuthPageFrame>
  )
}
