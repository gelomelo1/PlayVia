import { useState } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { getAuthErrorMessages, logout } from '../../api/auth-client'
import { useAuthStore } from '../../contexts/auth-store'
import { useRequireLogin } from '../../hooks/use-require-login'
import { useCreateServerNavigation } from '../../hooks/use-create-server-navigation'
import type { Page } from '../../types/page'

const pagePaths: Record<'games' | 'servers' | 'support', string> = {
  games: '/games',
  servers: '/my-servers',
  support: '/support',
}

function getCurrentPage(pathname: string): Page | null {
  if (pathname.startsWith('/games')) return 'games'
  if (pathname === '/my-servers') return 'servers'
  if (pathname === '/support') return 'support'
  return null
}

function getInitials(displayName: string) {
  return displayName
    .trim()
    .split(/\s+/)
    .slice(0, 2)
    .map((part) => part[0]?.toUpperCase() ?? '')
    .join('')
}

export function Header() {
  const [menuOpen, setMenuOpen] = useState(false)
  const [profileOpen, setProfileOpen] = useState(false)
  const [logoutError, setLogoutError] = useState<string | null>(null)
  const [isLoggingOut, setIsLoggingOut] = useState(false)
  const navigate = useNavigate()
  const location = useLocation()
  const currentPage = getCurrentPage(location.pathname)
  const { user, status, initialize, setUser } = useAuthStore()
  const requireLogin = useRequireLogin()
  const navigateToCreateServer = useCreateServerNavigation()

  const handleNavigation = (page: 'games' | 'servers' | 'support') => {
    setMenuOpen(false)
    if (page === 'servers' && !requireLogin(pagePaths.servers)) {
      return
    }
    navigate(pagePaths[page])
  }

  const handleCreateServer = () => {
    setMenuOpen(false)
    navigateToCreateServer()
  }

  const handleLogout = async () => {
    setLogoutError(null)
    setIsLoggingOut(true)
    try {
      await logout()
      setUser(null)
      setProfileOpen(false)
      navigate('/games')
    } catch (error) {
      setLogoutError(
        getAuthErrorMessages(
          error,
          'We could not log you out. Please try again.',
        )[0],
      )
    } finally {
      setIsLoggingOut(false)
    }
  }

  const navLink = (label: string, page: 'games' | 'servers') => {
    const active = currentPage === page
    const gated = page === 'servers' && !user

    return (
      <button
        type="button"
        onClick={() => handleNavigation(page)}
        title={gated ? 'Log in to view your servers' : undefined}
        className={`relative px-1 py-0.5 text-sm font-medium transition-colors ${
          active
            ? 'text-foreground'
            : `text-muted-foreground hover:text-secondary-foreground ${gated ? 'opacity-70 hover:opacity-100' : ''}`
        }`}
      >
        {label}
        {active && (
          <span className="absolute -bottom-[17px] left-0 right-0 h-[2px] rounded-full bg-primary" />
        )}
      </button>
    )
  }

  const authButtons =
    status === 'ready' && !user ? (
      <div className="flex items-center gap-2">
        <button
          type="button"
          onClick={() => navigate('/login')}
          className="rounded-md px-2 py-1.5 text-xs font-semibold text-secondary-foreground hover:bg-secondary hover:text-foreground sm:px-3 sm:py-2 sm:text-sm"
        >
          Log in
        </button>
        <button
          type="button"
          onClick={() => navigate('/register')}
          className="rounded-md border border-primary/40 bg-primary/10 px-2 py-1.5 text-xs font-semibold text-primary hover:bg-primary hover:text-primary-foreground sm:px-3 sm:py-2 sm:text-sm"
        >
          Register
        </button>
      </div>
    ) : status === 'error' ? (
      <button
        type="button"
        onClick={() => void initialize()}
        className="rounded-md px-3 py-2 text-xs font-semibold text-status-error hover:bg-status-error/10"
      >
        Retry sign-in check
      </button>
    ) : null

  return (
    <header className="sticky top-0 z-50 flex-shrink-0 border-b border-border bg-background/95 backdrop-blur-md">
      <div className="mx-auto flex h-14 max-w-screen-2xl items-center gap-2 px-4 sm:gap-4 sm:px-6">
        <button
          type="button"
          onClick={() => handleNavigation('games')}
          className="group flex flex-shrink-0 items-center gap-1.5 sm:gap-2"
        >
          <img src="/playvia.png" alt="" className="h-8 w-8 object-contain" />
          <span className="font-display text-lg font-bold tracking-wide text-foreground transition-colors group-hover:text-accent">
            Play<span className="text-primary">Via</span>
          </span>
        </button>

        <nav className="ml-4 hidden items-center gap-6 md:flex">
          {navLink('Games', 'games')}
          {navLink('My Servers', 'servers')}
        </nav>

        <div className="flex-1" />

        <button
          type="button"
          onClick={() => handleNavigation('support')}
          className={`group relative hidden rounded-md border p-2 transition-colors sm:block ${
            currentPage === 'support'
              ? 'border-primary/30 bg-primary/10 text-primary'
              : 'border-transparent text-muted-foreground hover:bg-secondary hover:text-foreground'
          }`}
          aria-label="Help & Support"
          title="Help & Support"
        >
          <svg
            className="h-5 w-5"
            fill="none"
            viewBox="0 0 24 24"
            stroke="currentColor"
            strokeWidth={2}
          >
            <path
              strokeLinecap="round"
              strokeLinejoin="round"
              d="M8.228 9a4 4 0 117.544 1.86c-.86 1.15-2.272 1.64-3.022 2.64M12 17h.01"
            />
            <circle cx="12" cy="12" r="9" />
          </svg>
          <span className="sr-only">Help & Support</span>
        </button>

        <button
          type="button"
          onClick={handleCreateServer}
          title={!user ? 'Log in to create a server' : undefined}
          className={`hidden items-center gap-2 rounded-md px-4 py-2 text-sm font-semibold shadow-lg transition-colors sm:flex ${
            user
              ? 'bg-primary text-primary-foreground shadow-primary/20 hover:bg-primary/90'
              : 'border border-primary/25 bg-primary/10 text-primary/80 shadow-transparent hover:bg-primary/20'
          }`}
        >
          <svg
            className="h-4 w-4"
            fill="none"
            viewBox="0 0 24 24"
            stroke="currentColor"
            strokeWidth={2.5}
          >
            <path
              strokeLinecap="round"
              strokeLinejoin="round"
              d="M12 4v16m8-8H4"
            />
          </svg>
          Create a Server
        </button>

        <div className="relative">
          {user ? (
            <>
              <button
                type="button"
                onClick={() => {
                  setLogoutError(null)
                  setProfileOpen((open) => !open)
                }}
                className="flex h-9 w-9 items-center justify-center rounded-full bg-gradient-to-br from-primary to-accent text-xs font-bold text-primary-foreground transition-all hover:ring-2 hover:ring-primary/50"
                aria-label="Account menu"
                aria-expanded={profileOpen}
              >
                {getInitials(user.displayName) || 'P'}
              </button>
              {profileOpen && (
                <div className="absolute right-0 top-12 z-50 w-64 rounded-lg border border-border bg-card p-3 shadow-xl">
                  <p className="truncate text-sm font-semibold text-foreground">
                    {user.displayName}
                  </p>
                  <p className="truncate text-xs text-muted-foreground">
                    {user.email}
                  </p>
                  {logoutError && (
                    <p role="alert" className="mt-2 text-xs text-status-error">
                      {logoutError}
                    </p>
                  )}
                  <button
                    type="button"
                    onClick={() => void handleLogout()}
                    disabled={isLoggingOut}
                    className="mt-3 w-full rounded-md border border-border px-3 py-2 text-left text-sm font-medium text-secondary-foreground hover:border-primary/40 hover:bg-secondary hover:text-foreground disabled:opacity-60"
                  >
                    {isLoggingOut ? 'Logging out…' : 'Log out'}
                  </button>
                </div>
              )}
            </>
          ) : (
            authButtons
          )}
        </div>

        <button
          type="button"
          onClick={() => setMenuOpen((open) => !open)}
          className="p-1.5 text-muted-foreground hover:text-foreground md:hidden"
          aria-label={menuOpen ? 'Close menu' : 'Open menu'}
          aria-expanded={menuOpen}
        >
          <svg
            className="h-5 w-5"
            fill="none"
            viewBox="0 0 24 24"
            stroke="currentColor"
            strokeWidth={2}
          >
            {menuOpen ? (
              <path
                strokeLinecap="round"
                strokeLinejoin="round"
                d="M6 18L18 6M6 6l12 12"
              />
            ) : (
              <path
                strokeLinecap="round"
                strokeLinejoin="round"
                d="M4 6h16M4 12h16M4 18h16"
              />
            )}
          </svg>
        </button>
      </div>

      {menuOpen && (
        <div className="space-y-1 border-t border-border bg-card/95 px-4 py-3 backdrop-blur-md md:hidden">
          <button
            type="button"
            onClick={() => handleNavigation('games')}
            className={`w-full rounded-md px-3 py-2.5 text-left text-sm font-medium ${
              currentPage === 'games'
                ? 'bg-primary/10 text-primary'
                : 'text-secondary-foreground hover:bg-secondary'
            }`}
          >
            Games
          </button>
          <button
            type="button"
            onClick={() => handleNavigation('servers')}
            title={!user ? 'Log in to view your servers' : undefined}
            className={`w-full rounded-md px-3 py-2.5 text-left text-sm font-medium ${
              currentPage === 'servers'
                ? 'bg-primary/10 text-primary'
                : `text-secondary-foreground hover:bg-secondary ${!user ? 'opacity-70 hover:opacity-100' : ''}`
            }`}
          >
            My Servers
          </button>
          <button
            type="button"
            onClick={() => handleNavigation('support')}
            className={`w-full rounded-md px-3 py-2.5 text-left text-sm font-medium ${
              currentPage === 'support'
                ? 'bg-primary/10 text-primary'
                : 'text-secondary-foreground hover:bg-secondary'
            }`}
          >
            Help & Support
          </button>
          <button
            type="button"
            onClick={handleCreateServer}
            title={!user ? 'Log in to create a server' : undefined}
            className={`w-full rounded-md px-3 py-2.5 text-left text-sm font-semibold ${
              user
                ? 'bg-primary text-primary-foreground'
                : 'border border-primary/25 bg-primary/10 text-primary/80'
            }`}
          >
            + Create a Server
          </button>
          {user ? (
            <div className="border-t border-border pt-3">
              <p className="px-3 text-sm font-semibold text-foreground">
                {user.displayName}
              </p>
              <p className="truncate px-3 text-xs text-muted-foreground">
                {user.email}
              </p>
              {logoutError && (
                <p role="alert" className="px-3 pt-2 text-xs text-status-error">
                  {logoutError}
                </p>
              )}
              <button
                type="button"
                onClick={() => void handleLogout()}
                disabled={isLoggingOut}
                className="mt-2 w-full rounded-md px-3 py-2.5 text-left text-sm font-medium text-secondary-foreground hover:bg-secondary disabled:opacity-60"
              >
                {isLoggingOut ? 'Logging out…' : 'Log out'}
              </button>
            </div>
          ) : (
            <div className="flex gap-2 border-t border-border pt-3">
              <button
                type="button"
                onClick={() => {
                  setMenuOpen(false)
                  navigate('/login')
                }}
                className="flex-1 rounded-md px-3 py-2.5 text-sm font-semibold text-secondary-foreground hover:bg-secondary"
              >
                Log in
              </button>
              <button
                type="button"
                onClick={() => {
                  setMenuOpen(false)
                  navigate('/register')
                }}
                className="flex-1 rounded-md border border-primary/40 bg-primary/10 px-3 py-2.5 text-sm font-semibold text-primary"
              >
                Register
              </button>
            </div>
          )}
        </div>
      )}
    </header>
  )
}
