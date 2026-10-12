import type { PropsWithChildren } from 'react'
import { Navigate, useLocation } from 'react-router'
import { useAuthStore } from '../../contexts/auth-store'

export function RequireAuth({ children }: PropsWithChildren) {
  const { user, status, error, initialize } = useAuthStore()
  const location = useLocation()

  if (status === 'idle' || status === 'loading') {
    return (
      <div className="flex min-h-[50vh] items-center justify-center text-sm text-muted-foreground">
        Checking your session…
      </div>
    )
  }

  if (status === 'error') {
    return (
      <div className="mx-auto flex min-h-[50vh] max-w-lg flex-col items-center justify-center px-4 text-center">
        <p className="text-sm text-status-error">{error}</p>
        <button
          type="button"
          onClick={() => void initialize()}
          className="mt-4 rounded-md border border-border bg-secondary px-4 py-2 text-sm font-semibold text-foreground hover:border-primary/50"
        >
          Try again
        </button>
      </div>
    )
  }

  if (!user) {
    return (
      <Navigate
        to="/login"
        replace
        state={{ returnTo: `${location.pathname}${location.search}` }}
      />
    )
  }

  return children
}
