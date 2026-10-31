/**
 * Root-relative paths of the server file manager ("" is the root). The
 * backend validates every path; these helpers only build them.
 */
export function joinPath(directory: string, name: string) {
  return directory ? `${directory}/${name}` : name
}

export function parentPath(path: string) {
  const index = path.lastIndexOf('/')
  return index < 0 ? '' : path.slice(0, index)
}

export function baseName(path: string) {
  return path.slice(path.lastIndexOf('/') + 1)
}

/** Each ancestor of a path with its name, starting below the root. */
export function pathCrumbs(path: string) {
  const parts = path ? path.split('/') : []
  return parts.map((name, index) => ({
    name,
    path: parts.slice(0, index + 1).join('/'),
  }))
}

/** Mirrors the backend's single-name rule for early feedback. */
export function isValidFileName(name: string) {
  return (
    name.length > 0 &&
    name.length <= 255 &&
    name.trim().length > 0 &&
    name !== '.' &&
    name !== '..' &&
    !/[/\\\p{Cc}\p{Cf}\p{Zl}\p{Zp}]/u.test(name)
  )
}

/** Saves a downloaded file through a temporary object URL. */
export function saveBlob(blob: Blob, fileName: string) {
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = fileName
  document.body.append(link)
  link.click()
  link.remove()
  window.setTimeout(() => URL.revokeObjectURL(url), 30_000)
}
