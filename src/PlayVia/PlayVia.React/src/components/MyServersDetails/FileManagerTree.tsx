import { useState } from 'react'
import { useGetApiMyServersServerIdFiles } from '../../api/generated/server-files/server-files'
import { joinPath } from '../../utils/server-files'

interface TreeProps {
  serverId: string
  root: string
  selected: string
  onSelect: (path: string) => void
}

/** One folder of the tree; its subfolders are listed when it is expanded. */
function FolderNode({
  serverId,
  root,
  path,
  name,
  depth,
  selected,
  onSelect,
}: TreeProps & { path: string; name: string; depth: number }) {
  const ancestorOfSelection =
    path === '' || selected === path || selected.startsWith(`${path}/`)
  const [expanded, setExpanded] = useState(ancestorOfSelection)
  const listing = useGetApiMyServersServerIdFiles(
    serverId,
    { root, path },
    { query: { enabled: expanded, staleTime: 30_000, retry: false } },
  )
  const folders =
    listing.data?.entries.filter(
      (entry) =>
        !entry.protected &&
        (entry.type === 'directory' || entry.isDirectoryLink),
    ) ?? []

  return (
    <li>
      <div
        className={`flex items-center gap-1 rounded px-1 py-0.5 ${selected === path ? 'bg-primary/15 text-foreground' : 'text-secondary-foreground hover:bg-secondary'}`}
        style={{ paddingLeft: `${depth * 12 + 4}px` }}
      >
        <button
          type="button"
          aria-label={expanded ? `Collapse ${name}` : `Expand ${name}`}
          aria-expanded={expanded}
          onClick={() => setExpanded((value) => !value)}
          className="w-4 flex-shrink-0 text-xs text-muted-foreground"
        >
          {expanded ? '▾' : '▸'}
        </button>
        <button
          type="button"
          onClick={() => onSelect(path)}
          className="min-w-0 flex-1 truncate text-left font-mono text-xs"
          title={path || '/'}
        >
          {name}
        </button>
      </div>
      {expanded && (
        <ul>
          {listing.isPending ? (
            <li
              className="px-2 py-0.5 text-[11px] text-muted-foreground"
              style={{ paddingLeft: `${depth * 12 + 24}px` }}
            >
              Loading…
            </li>
          ) : listing.isError ? (
            <li
              className="px-2 py-0.5 text-[11px] text-status-error"
              style={{ paddingLeft: `${depth * 12 + 24}px` }}
            >
              Not readable
            </li>
          ) : (
            folders.map((folder) => (
              <FolderNode
                key={folder.name}
                serverId={serverId}
                root={root}
                path={joinPath(path, folder.name)}
                name={folder.name}
                depth={depth + 1}
                selected={selected}
                onSelect={onSelect}
              />
            ))
          )}
        </ul>
      )}
    </li>
  )
}

/** The folder hierarchy of one storage root, loaded lazily per folder. */
export function FileManagerTree({
  rootLabel,
  ...props
}: TreeProps & { rootLabel: string }) {
  return (
    <nav aria-label="Folders" className="text-sm">
      <ul>
        <FolderNode {...props} path="" name={rootLabel} depth={0} />
      </ul>
    </nav>
  )
}
