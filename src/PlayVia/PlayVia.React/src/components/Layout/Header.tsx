import { useState } from 'react'
import { useLocation, useNavigate } from 'react-router'

type Page = '/' | '/my-servers' | '/server-detail' | '/create-server'

export function Header() {
  const [menuOpen, setMenuOpen] = useState(false)
  const navigate = useNavigate()
  const location = useLocation()

  const navLink = (label: string, page: Page) => {
    const active = location.pathname === page
    return (
      <button
        onClick={() => {
          handleNavigation(page)
          setMenuOpen(false)
        }}
        className={`text-sm font-medium transition-colors px-1 py-0.5 relative ${
          active
            ? 'text-foreground'
            : 'text-muted-foreground hover:text-secondary-foreground'
        }`}
      >
        {label}
        {active && (
          <span className="absolute -bottom-[17px] left-0 right-0 h-[2px] bg-primary rounded-full" />
        )}
      </button>
    )
  }

  const handleCreateServer = () => {
    console.log('Create Server clicked')
  }

  const handleNavigation = (page: Page) => {
    navigate(page)
  }

  return (
    <header className="sticky top-0 z-50 bg-background/95 backdrop-blur-md border-b border-border flex-shrink-0">
      <div className="max-w-screen-2xl mx-auto px-4 sm:px-6 h-14 flex items-center gap-4">
        {/* Logo */}
        <button
          onClick={() => handleNavigation('/')}
          className="flex items-center gap-2 flex-shrink-0 group"
        >
          <img
            src={'./playvia.png'}
            alt="PlayVia"
            className="h-8 w-8 object-contain"
          />
          <span className="font-display font-bold text-lg tracking-wide text-foreground group-hover:text-accent transition-colors">
            Play<span className="text-primary">Via</span>
          </span>
        </button>

        {/* Desktop nav */}
        <nav className="hidden md:flex items-center gap-6 ml-4">
          {navLink('Games', '/')}
          {navLink('My Servers', '/my-servers')}
        </nav>

        <div className="flex-1" />

        {/* Create Server CTA */}
        <button
          onClick={() => {
            handleCreateServer()
            setMenuOpen(false)
          }}
          className="hidden sm:flex items-center gap-2 px-4 py-2 rounded-md bg-primary text-primary-foreground font-semibold text-sm hover:bg-primary/90 transition-colors shadow-lg shadow-primary/20"
        >
          <svg
            className="w-4 h-4"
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

        {/* Avatar */}
        <button className="w-8 h-8 rounded-full bg-gradient-to-br from-primary to-accent flex items-center justify-center text-primary-foreground text-xs font-bold flex-shrink-0 hover:ring-2 hover:ring-primary/50 transition-all">
          AX
        </button>

        {/* Mobile hamburger */}
        <button
          onClick={() => setMenuOpen((v) => !v)}
          className="md:hidden p-1.5 text-muted-foreground hover:text-foreground"
          aria-label="Menu"
        >
          <svg
            className="w-5 h-5"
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

      {/* Mobile menu */}
      {menuOpen && (
        <div className="md:hidden border-t border-border bg-card/95 backdrop-blur-md px-4 py-3 space-y-1">
          <button
            onClick={() => {
              handleNavigation('/')
              setMenuOpen(false)
            }}
            className={`w-full text-left px-3 py-2.5 rounded-md text-sm font-medium ${
              location.pathname === '/'
                ? 'bg-primary/10 text-primary'
                : 'text-secondary-foreground hover:bg-secondary'
            }`}
          >
            Games
          </button>
          <button
            onClick={() => {
              handleNavigation('/my-servers')
              setMenuOpen(false)
            }}
            className={`w-full text-left px-3 py-2.5 rounded-md text-sm font-medium ${
              location.pathname === '/my-servers'
                ? 'bg-primary/10 text-primary'
                : 'text-secondary-foreground hover:bg-secondary'
            }`}
          >
            My Servers
          </button>
          <button
            onClick={() => {
              handleCreateServer()
              setMenuOpen(false)
            }}
            className="w-full text-left px-3 py-2.5 rounded-md text-sm font-semibold bg-primary text-primary-foreground"
          >
            + Create a Server
          </button>
        </div>
      )}
    </header>
  )
}
