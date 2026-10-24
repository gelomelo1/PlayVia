export interface WizardBackProps {
  onClick: () => void
  hidden?: boolean
}

export function WizardBack({ onClick, hidden }: WizardBackProps) {
  if (hidden) return null
  return (
    <button
      onClick={onClick}
      className="mt-5 px-5 py-2.5 rounded-md bg-secondary border border-border text-secondary-foreground text-sm font-medium hover:text-foreground"
    >
      Back
    </button>
  )
}
