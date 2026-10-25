import type { HostingMode } from '../api/generated/models'

export const HOSTING_MODE_LABELS: Record<HostingMode, string> = {
  local: 'Local',
  byoc: 'BYOC',
  playViaHosted: 'PlayVia Hosted',
  test: 'Test',
}
