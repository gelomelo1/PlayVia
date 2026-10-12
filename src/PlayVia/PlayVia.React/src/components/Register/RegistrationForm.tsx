import { useState } from 'react'
import { useForm, useWatch } from 'react-hook-form'
import { Link, useLocation } from 'react-router'
import { getAuthErrorMessages, register } from '../../api/auth-client'
import type { RegisterRequest } from '../../types/auth'

interface RegistrationFormValues extends RegisterRequest {
  confirmPassword: string
}

export function RegistrationForm() {
  const [successMessage, setSuccessMessage] = useState<string | null>(null)
  const [serverErrors, setServerErrors] = useState<string[]>([])
  const location = useLocation()
  const {
    register: registerField,
    handleSubmit,
    control,
    formState: { errors, isSubmitting },
  } = useForm<RegistrationFormValues>()
  const password = useWatch({ control, name: 'password' })

  const onSubmit = async (values: RegistrationFormValues) => {
    setSuccessMessage(null)
    setServerErrors([])
    try {
      const request: RegisterRequest = {
        displayName: values.displayName,
        email: values.email,
        password: values.password,
      }
      const response = await register(request)
      setSuccessMessage(response.message)
    } catch (error) {
      setServerErrors(
        getAuthErrorMessages(
          error,
          'We could not create your account. Please try again.',
        ),
      )
    }
  }

  if (successMessage) {
    return (
      <div
        role="status"
        className="rounded-md border border-status-running/30 bg-status-running/10 p-4"
      >
        <h2 className="font-display text-lg font-bold text-foreground">
          Check your inbox
        </h2>
        <p className="mt-2 text-sm leading-relaxed text-secondary-foreground">
          {successMessage}
        </p>
        <p className="mt-4 text-sm text-muted-foreground">
          Already confirmed?{' '}
          <Link
            to="/login"
            state={location.state}
            className="font-semibold text-accent hover:text-foreground"
          >
            Log in
          </Link>
        </p>
      </div>
    )
  }

  return (
    <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
      {serverErrors.length > 0 && (
        <div
          role="alert"
          className="rounded-md border border-status-error/30 bg-status-error/10 px-4 py-3 text-sm text-status-error"
        >
          {serverErrors.map((message) => (
            <p key={message}>{message}</p>
          ))}
        </div>
      )}

      <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
        Display name
        <input
          type="text"
          autoComplete="name"
          maxLength={160}
          aria-invalid={Boolean(errors.displayName)}
          className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground placeholder:text-muted-foreground"
          placeholder="How should we call you?"
          {...registerField('displayName', {
            required: 'Enter a display name.',
            maxLength: {
              value: 160,
              message: 'Display names must be 160 characters or fewer.',
            },
            validate: (value) =>
              value.trim().length > 0 || 'Enter a display name.',
          })}
        />
        {errors.displayName && (
          <span className="block text-xs text-status-error">
            {errors.displayName.message}
          </span>
        )}
      </label>

      <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
        Email address
        <input
          type="email"
          autoComplete="email"
          maxLength={256}
          aria-invalid={Boolean(errors.email)}
          className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground placeholder:text-muted-foreground"
          placeholder="you@example.com"
          {...registerField('email', {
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
        {errors.email && (
          <span className="block text-xs text-status-error">
            {errors.email.message}
          </span>
        )}
      </label>

      <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
        Password
        <input
          type="password"
          autoComplete="new-password"
          aria-invalid={Boolean(errors.password)}
          className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground placeholder:text-muted-foreground"
          placeholder="Create a strong password"
          {...registerField('password', {
            required: 'Create a password.',
            minLength: {
              value: 12,
              message: 'Use at least 12 characters.',
            },
            maxLength: {
              value: 128,
              message: 'Use no more than 128 characters.',
            },
            pattern: {
              value:
                /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).{12,128}$/,
              message:
                'Include a lowercase letter, uppercase letter, number, and special character.',
            },
          })}
        />
        {errors.password && (
          <span className="block text-xs text-status-error">
            {errors.password.message}
          </span>
        )}
        <span className="block text-xs font-normal text-muted-foreground">
          12–128 characters with lowercase, uppercase, a number, and a special
          character.
        </span>
      </label>

      <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
        Confirm password
        <input
          type="password"
          autoComplete="new-password"
          aria-invalid={Boolean(errors.confirmPassword)}
          className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground placeholder:text-muted-foreground"
          placeholder="Enter your password again"
          {...registerField('confirmPassword', {
            required: 'Confirm your password.',
            validate: (value) =>
              value === password || 'Passwords do not match.',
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
        {isSubmitting ? 'Creating account…' : 'Create account'}
      </button>

      <p className="text-center text-sm text-muted-foreground">
        Already have an account?{' '}
        <Link
          to="/login"
          state={location.state}
          className="font-semibold text-accent hover:text-foreground"
        >
          Log in
        </Link>
      </p>
    </form>
  )
}
