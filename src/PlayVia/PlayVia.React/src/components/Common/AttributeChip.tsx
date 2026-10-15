interface AttributeChipProps {
  title: string
  foregroundColor: string
  backgroundColor: string
  outlineColor: string
  size?: 'sm' | 'md'
}

export default function AttributeChip({
  title,
  foregroundColor,
  backgroundColor,
  outlineColor,
  size = 'md',
}: AttributeChipProps) {
  const sizeClasses =
    size === 'sm' ? 'text-[9px] px-1.5 py-0.5' : 'text-[10px] px-2 py-0.5'

  return (
    <span
      className={`inline-flex whitespace-nowrap uppercase tracking-wider font-bold rounded border ${sizeClasses} ${foregroundColor} ${backgroundColor} ${outlineColor}`}
    >
      {title}
    </span>
  )
}
