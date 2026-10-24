export interface WizardActionsProps {
  onBack: () => void
  onNext: () => void
  nextLabel: string
  backHidden?: boolean
  nextDisabled?: boolean
  className?: string
}

export function WizardActions({
  onBack,
  onNext,
  nextLabel,
  backHidden = false,
  nextDisabled = false,
  className = '',
}: WizardActionsProps) {
  return (
    <div
      className={`flex items-center justify-between gap-3 pt-1 ${className}`}
    >
      {backHidden ? (
        <span />
      ) : (
        <button
          type="button"
          onClick={onBack}
          className="px-5 py-2.5 rounded-md bg-secondary border border-border text-secondary-foreground text-sm font-medium hover:text-foreground"
        >
          Back
        </button>
      )}
      <button
        type="button"
        onClick={onNext}
        disabled={nextDisabled}
        className="px-6 py-2.5 rounded-md bg-primary text-primary-foreground text-sm font-semibold hover:bg-primary/90 disabled:cursor-not-allowed disabled:opacity-50"
      >
        {nextLabel}
      </button>
    </div>
  )
}
