import type { PropsWithChildren } from 'react'
import { AuthSocialButtons } from './AuthSocialButtons'

interface AuthPageFrameProps extends PropsWithChildren {
  title: string
  description: string
}

export function AuthPageFrame({
  title,
  description,
  children,
}: AuthPageFrameProps) {
  return (
    <section className="relative flex min-h-[calc(100vh-3.5rem)] items-center justify-center overflow-hidden px-4 py-10 sm:px-6">
      <div className="pointer-events-none absolute inset-0 bg-[radial-gradient(circle_at_50%_35%,rgba(41,121,255,0.14),transparent_36%),radial-gradient(circle_at_85%_80%,rgba(41,212,255,0.08),transparent_28%)]" />
      <div className="relative w-full max-w-md rounded-xl border border-border bg-card/95 p-6 shadow-2xl shadow-black/20 backdrop-blur sm:p-8">
        <div className="mb-6 text-center">
          <div className="mx-auto mb-4 flex h-12 w-12 items-center justify-center rounded-xl border border-primary/30 bg-primary/10 font-display text-xl font-extrabold text-foreground">
            <span>
              P<span className="text-primary">V</span>
            </span>
          </div>
          <h1 className="font-display text-3xl font-extrabold text-foreground">
            {title}
          </h1>
          <p className="mt-2 text-sm leading-relaxed text-muted-foreground">
            {description}
          </p>
        </div>

        {children}

        <div className="my-5 flex items-center gap-3">
          <span className="h-px flex-1 bg-border" />
          <span className="text-[10px] font-semibold uppercase tracking-[0.16em] text-muted-foreground">
            or sign in with
          </span>
          <span className="h-px flex-1 bg-border" />
        </div>

        <AuthSocialButtons />
      </div>
    </section>
  )
}
