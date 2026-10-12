import { useNavigate } from 'react-router'
import { useAuthStore } from '../../contexts/auth-store'
import { useRequireLogin } from '../../hooks/use-require-login'

export function IntroductionSection() {
  const navigate = useNavigate()
  const user = useAuthStore((state) => state.user)
  const requireLogin = useRequireLogin()

  const onGlobalCreate = () => {
    if (!requireLogin('/games')) {
      return
    }
    console.log('Global create server clicked')
  }

  const onSupport = () => {
    navigate('/support')
  }

  return (
    <section className="relative overflow-hidden rounded-xl border border-primary/20 bg-card mb-8">
      <div className="absolute inset-0 bg-[radial-gradient(circle_at_80%_20%,rgba(41,212,255,0.14),transparent_32%),linear-gradient(120deg,rgba(41,121,255,0.12),transparent_48%)]" />
      <div className="absolute right-0 top-0 h-full w-1/2 opacity-30 hidden md:block">
        <div className="absolute right-16 top-7 w-36 h-20 border border-primary/30 rounded-lg skew-x-[-10deg]" />
        <div className="absolute right-8 top-14 w-36 h-20 border border-accent/20 rounded-lg skew-x-[-10deg]" />
        <div className="absolute right-24 bottom-3 flex gap-1">
          {[0, 1, 2, 3, 4, 5].map((item) => (
            <span
              key={item}
              className="w-1.5 h-1.5 rounded-full bg-accent/60"
            />
          ))}
        </div>
      </div>
      <div className="relative max-w-3xl p-6 sm:p-8">
        <div className="flex items-center gap-2 text-xs uppercase tracking-[0.2em] text-accent font-semibold mb-3">
          <span className="w-8 h-px bg-accent" />
          Game server management, simplified
        </div>
        <h1 className="font-display font-extrabold text-3xl sm:text-5xl text-foreground leading-tight">
          Your Game. Your Server.{' '}
          <span className="text-transparent bg-clip-text bg-gradient-to-r from-primary to-accent">
            Your Rules.
          </span>
        </h1>
        <p className="text-sm sm:text-base text-secondary-foreground leading-relaxed mt-3 max-w-2xl">
          Discover your favorite games, choose a server configuration, and
          launch your own game server in just a few clicks. PlayVia makes
          hosting and managing servers simple.
        </p>
        <div className="flex flex-wrap gap-3 mt-5">
          <button
            onClick={onGlobalCreate}
            title={!user ? 'Log in to create a server' : undefined}
            className={`flex items-center gap-2 rounded-md px-5 py-2.5 text-sm font-semibold shadow-lg ${
              user
                ? 'bg-primary text-primary-foreground shadow-primary/20 hover:bg-primary/90'
                : 'border border-primary/25 bg-primary/10 text-primary/80 shadow-transparent hover:bg-primary/20'
            }`}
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
          <button
            onClick={onSupport}
            className="px-5 py-2.5 rounded-md bg-secondary border border-border text-secondary-foreground font-semibold text-sm hover:text-foreground hover:border-primary/40"
          >
            Learn More
          </button>
        </div>
      </div>
    </section>
  )
}
