import { useState } from 'react'
import { useForm, useWatch } from 'react-hook-form'
import { Link, useLocation, useNavigate } from 'react-router'
import { getAuthErrorMessages, login } from '../../api/auth-client'
import { useAuthStore } from '../../contexts/auth-store'
import type { LoginRequest } from '../../types/auth'

function getReturnTo(state: unknown) {
  if (
    typeof state === 'object' &&
    state !== null &&
    'returnTo' in state &&
    typeof state.returnTo === 'string' &&
    state.returnTo.startsWith('/') &&
    !state.returnTo.startsWith('//')
  ) {
    return state.returnTo
  }

  return '/games'
}

export function LoginForm() {
  const [serverErrors, setServerErrors] = useState<string[]>([])
  const setUser = useAuthStore((state) => state.setUser)
  const location = useLocation()
  const navigate = useNavigate()
  const {
    register,
    handleSubmit,
    control,
    formState: { errors, isSubmitting },
  } = useForm<LoginRequest>()
  const email = useWatch({ control, name: 'email' })

  const onSubmit = async (values: LoginRequest) => {
    setServerErrors([])
    try {
      const user = await login(values)
      setUser(user)
      navigate(getReturnTo(location.state), { replace: true })
    } catch (error) {
      setServerErrors(
        getAuthErrorMessages(
          error,
          'We could not sign you in. Please try again.',
        ),
      )
    }
  }

  return (
    <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
      {typeof location.state === 'object' &&
        location.state !== null &&
        'registrationSuccess' in location.state &&
        location.state.registrationSuccess === true && (
          <p
            role="status"
            className="rounded-md border border-status-running/30 bg-status-running/10 px-4 py-3 text-sm text-secondary-foreground"
          >
            Your account is ready. Sign in to continue.
          </p>
        )}
      {typeof location.state === 'object' &&
        location.state !== null &&
        'passwordResetSuccess' in location.state &&
        location.state.passwordResetSuccess === true && (
          <p
            role="status"
            className="rounded-md border border-status-running/30 bg-status-running/10 px-4 py-3 text-sm text-secondary-foreground"
          >
            Your password has been reset. Sign in with your new password.
          </p>
        )}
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
        Email address
        <input
          type="email"
          autoComplete="email"
          aria-invalid={Boolean(errors.email)}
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
          autoComplete="current-password"
          aria-invalid={Boolean(errors.password)}
          className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground placeholder:text-muted-foreground"
          placeholder="Your password"
          {...register('password', { required: 'Enter your password.' })}
        />
        {errors.password && (
          <span className="block text-xs text-status-error">
            {errors.password.message}
          </span>
        )}
      </label>

      <p className="-mt-2 text-right text-sm">
        <Link
          to="/forgot-password"
          state={{ email }}
          className="font-semibold text-accent hover:text-foreground"
        >
          Forgot password?
        </Link>
      </p>

      <button
        type="submit"
        disabled={isSubmitting}
        className="w-full rounded-md bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground shadow-lg shadow-primary/20 hover:bg-primary/90 disabled:cursor-wait disabled:opacity-60"
      >
        {isSubmitting ? 'Signing in…' : 'Log in'}
      </button>

      <p className="text-center text-sm text-muted-foreground">
        New to PlayVia?{' '}
        <Link
          to="/register"
          state={location.state}
          className="font-semibold text-accent hover:text-foreground"
        >
          Create an account
        </Link>
      </p>
    </form>
  )
}
