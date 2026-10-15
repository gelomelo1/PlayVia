import { useEffect, useState } from 'react'
import axios from 'axios'
import { useForm, useWatch } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import {
  checkDisplayNameAvailability,
  completeRegistration,
  verifyRegistration,
} from '../api/auth-client'
import { AuthPageFrame } from '../components/Common/AuthPageFrame'

interface RegistrationValues {
  displayName: string
  password: string
  confirmPassword: string
}

interface RegistrationLink {
  registrationId: string
  token: string
}

type NameAvailability = 'checking' | 'available' | 'taken' | 'failed'

interface NameAvailabilityResult {
  name: string
  state: NameAvailability
  message: string
}

const registrationIdKey = 'playvia-registration-id'
const registrationTokenKey = 'playvia-registration-token'
const displayNamePattern = /^[A-Za-z0-9_-]{3,32}$/

function readRegistrationLink(): RegistrationLink | null {
  const fragment = new URLSearchParams(window.location.hash.slice(1))
  const id = fragment.get('registrationId')
  const encoded = fragment.get('token')
  if (id && encoded) {
    try {
      const base64 = encoded.replace(/-/g, '+').replace(/_/g, '/')
      const padded = base64.padEnd(Math.ceil(base64.length / 4) * 4, '=')
      const token = new TextDecoder().decode(
        Uint8Array.from(atob(padded), (character) => character.charCodeAt(0)),
      )
      sessionStorage.setItem(registrationIdKey, id)
      sessionStorage.setItem(registrationTokenKey, token)
      return { registrationId: id, token }
    } catch {
      return null
    }
  }

  const registrationId = sessionStorage.getItem(registrationIdKey)
  const token = sessionStorage.getItem(registrationTokenKey)
  return registrationId && token ? { registrationId, token } : null
}

function clearRegistrationLink() {
  sessionStorage.removeItem(registrationIdKey)
  sessionStorage.removeItem(registrationTokenKey)
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null
}

export function CompleteRegistrationPage() {
  const navigate = useNavigate()
  const [registrationLink] = useState(readRegistrationLink)
  const [linkState, setLinkState] = useState<
    | 'checking'
    | 'valid'
    | 'invalid'
    | 'token-expired'
    | 'registration-expired'
    | 'already-completed'
    | 'error'
  >(registrationLink ? 'checking' : 'invalid')
  const [submitError, setSubmitError] = useState<string | null>(null)
  const [verificationAttempt, setVerificationAttempt] = useState(0)
  const [nameAvailability, setNameAvailability] =
    useState<NameAvailabilityResult | null>(null)
  const {
    register,
    handleSubmit,
    control,
    formState: { errors, isSubmitting },
  } = useForm<RegistrationValues>()
  const displayName = useWatch({ control, name: 'displayName' }) ?? ''
  const password = useWatch({ control, name: 'password' }) ?? ''
  const nameCandidate = displayName.trim()
  const nameState: NameAvailability | 'empty' | 'invalid' = !nameCandidate
    ? 'empty'
    : !displayNamePattern.test(nameCandidate)
      ? 'invalid'
      : nameAvailability?.name === nameCandidate
        ? nameAvailability.state
        : 'checking'
  const nameMessage =
    nameState === 'invalid'
      ? 'Use 3-32 letters, numbers, underscores, or hyphens.'
      : nameAvailability?.name === nameCandidate
        ? nameAvailability.message
        : null

  useEffect(() => {
    if (window.location.hash) {
      window.history.replaceState(
        null,
        '',
        `${window.location.pathname}${window.location.search}`,
      )
    }
  }, [])

  useEffect(() => {
    if (!registrationLink) return
    let cancelled = false
    void verifyRegistration(
      registrationLink.registrationId,
      registrationLink.token,
    )
      .then((response) => {
        if (cancelled) return
        setLinkState(
          response.isValid
            ? 'valid'
            : response.status === 'token-expired'
              ? 'token-expired'
              : response.status === 'registration-expired'
                ? 'registration-expired'
                : response.status === 'already-completed'
                  ? 'already-completed'
                  : 'invalid',
        )
        if (!response.isValid) clearRegistrationLink()
      })
      .catch((error: unknown) => {
        if (cancelled) return
        if (axios.isAxiosError(error) && error.response?.status === 400) {
          clearRegistrationLink()
          setLinkState('invalid')
        } else {
          setLinkState('error')
        }
      })
    return () => {
      cancelled = true
    }
  }, [registrationLink, verificationAttempt])

  useEffect(() => {
    const candidate = displayName.trim()
    if (!candidate || !displayNamePattern.test(candidate)) return

    const controller = new AbortController()
    const timer = window.setTimeout(() => {
      void checkDisplayNameAvailability(candidate, controller.signal)
        .then((result) => {
          if (controller.signal.aborted) return
          setNameAvailability({
            name: candidate,
            state: !result.isValid
              ? 'failed'
              : result.isAvailable
                ? 'available'
                : 'taken',
            message:
              result.message ??
              (result.isAvailable ? 'Available' : 'Already taken'),
          })
        })
        .catch(() => {
          if (!controller.signal.aborted) {
            setNameAvailability({
              name: candidate,
              state: 'failed',
              message:
                'Availability check failed. The server will still validate it.',
            })
          }
        })
    }, 400)

    return () => {
      window.clearTimeout(timer)
      controller.abort()
    }
  }, [displayName])

  const onSubmit = async (values: RegistrationValues) => {
    if (!registrationLink) return
    setSubmitError(null)
    try {
      await completeRegistration({
        registrationId: registrationLink.registrationId,
        token: registrationLink.token,
        displayName: values.displayName.trim(),
        password: values.password,
      })
      clearRegistrationLink()
      navigate('/login', { state: { registrationSuccess: true } })
    } catch (error) {
      const responseData: unknown = axios.isAxiosError(error)
        ? error.response?.data
        : null
      if (isRecord(responseData) && typeof responseData.message === 'string') {
        setSubmitError(responseData.message)
      } else if (isRecord(responseData) && isRecord(responseData.errors)) {
        const messages = Object.values(responseData.errors).flatMap((value) =>
          Array.isArray(value)
            ? value.filter((item): item is string => typeof item === 'string')
            : [],
        )
        setSubmitError(
          messages.join(' ') ||
            'We could not complete registration. Please try again.',
        )
      } else if (
        isRecord(responseData) &&
        typeof responseData.detail === 'string'
      ) {
        setSubmitError(responseData.detail)
      } else {
        setSubmitError('We could not complete registration. Please try again.')
      }
    }
  }

  const stateDescription = {
    checking: 'Validating your email link…',
    invalid: 'This registration link is invalid or has already been used.',
    'token-expired':
      'This verification link has expired. Request a new link to continue.',
    'registration-expired':
      'This registration has expired. Start again with your email address.',
    'already-completed':
      'This registration has already been completed. You can sign in to your account.',
    error:
      'We could not validate this link. Check your connection and try again.',
    valid: '',
  }[linkState]

  return (
    <AuthPageFrame
      title="Complete your account"
      description="Choose your public display name and password."
    >
      {linkState !== 'valid' ? (
        <div className="space-y-4">
          <p
            role={linkState === 'checking' ? 'status' : 'alert'}
            className="text-sm text-secondary-foreground"
          >
            {stateDescription}
          </p>
          {linkState === 'already-completed' && (
            <Link
              to="/login"
              className="font-semibold text-accent hover:text-foreground"
            >
              Go to sign in
            </Link>
          )}
          {(linkState === 'token-expired' ||
            linkState === 'registration-expired' ||
            linkState === 'invalid') && (
            <p className="text-sm">
              <Link
                to={
                  linkState === 'token-expired'
                    ? '/registration-sent'
                    : '/register'
                }
                className="font-semibold text-accent hover:text-foreground"
              >
                {linkState === 'token-expired'
                  ? 'Request a new verification link'
                  : 'Start registration again'}
              </Link>
            </p>
          )}
          {linkState === 'error' && (
            <button
              type="button"
              onClick={() => {
                setLinkState('checking')
                setVerificationAttempt((attempt) => attempt + 1)
              }}
              className="font-semibold text-accent"
            >
              Try again
            </button>
          )}
        </div>
      ) : (
        <form
          onSubmit={handleSubmit(onSubmit)}
          className="space-y-4"
          noValidate
        >
          {submitError && (
            <p role="alert" className="text-sm text-status-error">
              {submitError}
            </p>
          )}
          <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
            Display name
            <input
              autoComplete="nickname"
              maxLength={32}
              aria-invalid={
                Boolean(errors.displayName) ||
                nameState === 'taken' ||
                nameState === 'invalid'
              }
              className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground"
              {...register('displayName', {
                required: 'Choose a display name.',
                pattern: {
                  value: displayNamePattern,
                  message:
                    'Use 3-32 letters, numbers, underscores, or hyphens.',
                },
              })}
            />
            <span
              role="status"
              className={`block text-xs ${nameState === 'taken' || nameState === 'invalid' || nameState === 'failed' ? 'text-status-error' : 'text-muted-foreground'}`}
            >
              {nameState === 'checking'
                ? 'Checking availability…'
                : nameState === 'available'
                  ? `✓ ${nameMessage}`
                  : nameState === 'taken' || nameState === 'invalid'
                    ? `✕ ${nameMessage}`
                    : nameMessage}
            </span>
            {errors.displayName && (
              <span className="block text-xs text-status-error">
                {errors.displayName.message}
              </span>
            )}
          </label>
          <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
            Password
            <input
              type="password"
              autoComplete="new-password"
              {...register('password', {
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
                    'Include lowercase, uppercase, a number, and a special character.',
                },
              })}
              aria-invalid={Boolean(errors.password)}
              className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground"
            />
            {errors.password && (
              <span className="block text-xs text-status-error">
                {errors.password.message}
              </span>
            )}
            <span className="block text-xs font-normal text-muted-foreground">
              12–128 characters with lowercase, uppercase, a number, and a
              special character.
            </span>
          </label>
          <label className="block space-y-1.5 text-sm font-medium text-secondary-foreground">
            Confirm password
            <input
              type="password"
              autoComplete="new-password"
              {...register('confirmPassword', {
                required: 'Confirm your password.',
                validate: (value) =>
                  value === password || 'Passwords do not match.',
              })}
              aria-invalid={Boolean(errors.confirmPassword)}
              className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground"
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
        </form>
      )}
    </AuthPageFrame>
  )
}
