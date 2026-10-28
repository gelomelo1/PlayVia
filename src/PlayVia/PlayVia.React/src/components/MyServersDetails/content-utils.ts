import type { ContentUploadLimitsDto } from '../../api/generated/models'
import { formatBytes } from '../../utils/format'
import { getApiProblem } from '../../utils/api-problem'

/** One message per issue, e.g. each invalid file of an archive. */
export function describeProblem(error: unknown, fallback: string) {
  const problem = getApiProblem(error, fallback)
  const details = problem.issues
    .filter((issue) => issue.message !== problem.message)
    .map((issue) =>
      issue.property ? `${issue.property}: ${issue.message}` : issue.message,
    )
  return [problem.message, ...details].join(' ')
}

/** Early checks only for quick feedback; the backend validates every archive. */
export function checkArchive(
  file: File,
  limits: ContentUploadLimitsDto,
): string | null {
  if (!file.name.toLowerCase().endsWith('.zip')) return 'Choose a .zip archive.'
  if (file.size > limits.maxArchiveBytes) {
    return `The archive is larger than the ${formatBytes(limits.maxArchiveBytes)} limit.`
  }
  if (file.size === 0) return 'The archive is empty.'
  return null
}
