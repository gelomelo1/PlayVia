export function AuthSocialButtons() {
  return (
    <div className="grid grid-cols-2 gap-3">
      <button
        type="button"
        disabled
        className="flex cursor-not-allowed items-center justify-center gap-2 rounded-md border border-border bg-secondary/50 px-3 py-2.5 text-sm font-medium text-muted-foreground opacity-70"
        title="Google sign-in is not available yet"
      >
        <span className="font-display font-bold text-base">G</span>
        Google
      </button>
      <button
        type="button"
        disabled
        className="flex cursor-not-allowed items-center justify-center gap-2 rounded-md border border-border bg-secondary/50 px-3 py-2.5 text-sm font-medium text-muted-foreground opacity-70"
        title="Facebook sign-in is not available yet"
      >
        <span className="font-display font-bold text-base">f</span>
        Facebook
      </button>
    </div>
  )
}
