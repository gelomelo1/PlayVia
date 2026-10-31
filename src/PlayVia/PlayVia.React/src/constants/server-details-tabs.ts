/**
 * The fixed layout of My Server Details. Every server shows the same tabs in
 * the same order; unsupported capabilities explain themselves inside a tab
 * instead of removing or reordering it.
 */
export type DetailsTab =
  'general' | 'performance' | 'billing' | 'backup' | 'config' | 'management'

export const DETAILS_TABS: { id: DetailsTab; label: string }[] = [
  { id: 'general', label: 'General' },
  { id: 'performance', label: 'Performance' },
  { id: 'billing', label: 'Billing' },
  { id: 'backup', label: 'Backup' },
  { id: 'config', label: 'Config' },
  { id: 'management', label: 'Management' },
]

export function isDetailsTab(value: string | null): value is DetailsTab {
  return DETAILS_TABS.some((tab) => tab.id === value)
}

export type ManagementTab = 'cli' | 'files' | 'console' | 'managed'

export const MANAGEMENT_TABS: { id: ManagementTab; label: string }[] = [
  { id: 'cli', label: 'Command Line CLI' },
  { id: 'files', label: 'File Manager' },
  { id: 'console', label: 'Game Server Console' },
  { id: 'managed', label: 'Managed Config' },
]

export function isManagementTab(value: string | null): value is ManagementTab {
  return MANAGEMENT_TABS.some((tab) => tab.id === value)
}
