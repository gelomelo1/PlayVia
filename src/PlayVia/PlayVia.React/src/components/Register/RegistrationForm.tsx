import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { startRegistration } from '../../api/auth-client'

interface RegistrationValues {
  email: string
}

export function RegistrationForm() {
  const navigate = useNavigate()
  const [error, setError] = useState<string | null>(null)
  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<RegistrationValues>()

  const onSubmit = async ({ email }: RegistrationValues) => {
    setError(null)
    try {
      await startRegistration(email.trim())
      navigate('/registration-sent', { state: { email: email.trim() } })
    } catch {
      setError('We could not process that request. Please try again shortly.')
    }
  }

  return (
    <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
      {error && (
        <p role="alert" className="text-sm text-status-error">
          {error}
        </p>
      )}
      <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
        Email address
        <input
          type="email"
          autoComplete="email"
          maxLength={256}
          aria-invalid={Boolean(errors.email)}
          className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground"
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
        {errors.email && (
          <span className="block text-xs text-status-error">
            {errors.email.message}
          </span>
        )}
      </label>
      <button
        type="submit"
        disabled={isSubmitting}
        className="w-full rounded-md bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground shadow-lg shadow-primary/20 hover:bg-primary/90 disabled:cursor-wait disabled:opacity-60"
      >
        {isSubmitting ? 'Sending link…' : 'Continue with email'}
      </button>
      <p className="text-center text-sm text-muted-foreground">
        Already have an account?{' '}
        <Link
          to="/login"
          className="font-semibold text-accent hover:text-foreground"
        >
          Log in
        </Link>
      </p>
    </form>
  )
}
