export type DetailsTab =
  'general' | 'performance' | 'management' | 'mods' | 'worlds' | 'backups'

export const TABS: { id: DetailsTab; label: string; feature?: string }[] = [
  { id: 'general', label: 'General' },
  { id: 'performance', label: 'Performance' },
  { id: 'management', label: 'Management' },
  { id: 'mods', label: 'Mods', feature: 'mod-management' },
  { id: 'worlds', label: 'Worlds', feature: 'world-management' },
  { id: 'backups', label: 'Backups' },
]

export function isDetailsTab(value: string | null): value is DetailsTab {
  return TABS.some((tab) => tab.id === value)
}
