import { describe, expect, it } from 'vitest'
import {
  baseName,
  isValidFileName,
  joinPath,
  parentPath,
  pathCrumbs,
} from './server-files'

describe('server file paths', () => {
  it('builds root-relative paths', () => {
    expect(joinPath('', 'world')).toBe('world')
    expect(joinPath('world', 'region')).toBe('world/region')
    expect(parentPath('world/region/r.0.0.mca')).toBe('world/region')
    expect(parentPath('world')).toBe('')
    expect(baseName('world/level.dat')).toBe('level.dat')
    expect(pathCrumbs('world/region')).toEqual([
      { name: 'world', path: 'world' },
      { name: 'region', path: 'world/region' },
    ])
  })

  it('rejects names that are not a single safe segment', () => {
    expect(isValidFileName('server.properties')).toBe(true)
    expect(isValidFileName('with spaces.txt')).toBe(true)
    for (const name of ['', '.', '..', 'a/b', 'a\\b', 'tab\t', '‮', ' ']) {
      expect(isValidFileName(name)).toBe(false)
    }
  })
})
