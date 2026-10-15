import { useState, type FormEvent } from 'react'
import { Link, useLocation } from 'react-router'
import { resendRegistration } from '../api/auth-client'
import { AuthPageFrame } from '../components/Common/AuthPageFrame'

export function RegistrationSentPage() {
  const location = useLocation()
  const initialEmail =
    typeof location.state?.email === 'string' ? location.state.email : ''
  const [email, setEmail] = useState(initialEmail)
  const [message, setMessage] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [isSending, setIsSending] = useState(false)

  const onResend = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)
    setMessage(null)
    setIsSending(true)
    try {
      const response = await resendRegistration(email.trim())
      setMessage(response.message)
    } catch {
      setError('We could not process that request. Please try again shortly.')
    } finally {
      setIsSending(false)
    }
  }

  return (
    <AuthPageFrame
      title="Check your inbox"
      description="If this email address is eligible for registration, we will send you a link to continue."
    >
      <form onSubmit={onResend} className="space-y-4">
        {message && (
          <p role="status" className="text-sm text-secondary-foreground">
            {message}
          </p>
        )}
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
            required
            maxLength={256}
            value={email}
            onChange={(event) => setEmail(event.target.value)}
            className="w-full rounded-md border border-border bg-background px-3 py-2.5 text-foreground"
          />
        </label>
        <button
          type="submit"
          disabled={isSending || !email.trim()}
          className="w-full rounded-md border border-border px-4 py-2.5 text-sm font-semibold text-foreground hover:bg-muted disabled:cursor-wait disabled:opacity-60"
        >
          {isSending ? 'Requesting…' : 'Send another link'}
        </button>
        <p className="text-center text-sm text-muted-foreground">
          <Link
            to="/register"
            className="font-semibold text-accent hover:text-foreground"
          >
            Try another email
          </Link>
        </p>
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
    </AuthPageFrame>
  )
}
