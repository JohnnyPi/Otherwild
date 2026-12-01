import { useState } from 'react'
import type { FocusEvent, KeyboardEvent, ReactNode } from 'react'
import type { StudioProject } from '../project/model'
import { kindLabel, statusLabel } from '../project/model'
import type { SubjectKey } from '../project/subjects'
import { packAccess, subjectOf } from '../project/subjects'
import { domId, treeItemId } from './domIds'
import type { TreeRow } from './tree'
import { tabStop, treeMove, treeRows } from './tree'

export interface ExplorerProps {
  readonly project: StudioProject
  readonly selection: SubjectKey | null
  /** The rows the user collapsed (kept by the shell, so they survive the explorer being hidden). */
  readonly collapsed: readonly SubjectKey[]
  readonly onSelect: (key: SubjectKey) => void
  readonly onOpen: (key: SubjectKey) => void
  readonly onExpand: (key: SubjectKey, expanded: boolean) => void
}

/**
 * The explorer's view of a project: the project, its packs and each pack's definitions, as an ARIA tree (VA.1-D).
 * One row is in the tab order; the arrow keys, Home, End and a first letter move between rows, Right and Left expand
 * and collapse, Space selects and Enter opens (`tree.ts`). With the mouse, a click selects, a double-click opens and
 * the ▸/▾ marker expands or collapses. Focus and selection look different: a ring for focus, a fill for selection.
 * The sample project says it's a fixture before anything else.
 */
export function Explorer({ project, selection, collapsed, onSelect, onOpen, onExpand }: ExplorerProps) {
  const [focused, setFocused] = useState<SubjectKey | null>(null)
  const rows = treeRows(project, collapsed)
  const stop = tabStop(rows, project, focused, selection)

  const onFocus = (event: FocusEvent<HTMLUListElement>) => {
    const key = rowKeyOf(event.target)
    if (key !== null && event.target.getAttribute('role') === 'treeitem') setFocused(key)
  }

  const onKeyDown = (event: KeyboardEvent<HTMLUListElement>) => {
    if (event.ctrlKey || event.altKey || event.metaKey) return
    const key = rowKeyOf(event.target)
    if (key === null) return
    const move = treeMove(rows, key, event.key)
    if (move === null) return
    event.preventDefault()
    switch (move.type) {
      case 'focus':
        document.getElementById(treeItemId(move.key))?.focus()
        break
      case 'expand':
        onExpand(move.key, true)
        break
      case 'collapse':
        onExpand(move.key, false)
        break
      case 'select':
        onSelect(move.key)
        break
      case 'open':
        onOpen(move.key)
        break
    }
  }

  function item(row: TreeRow): ReactNode {
    return (
      <TreeItem
        key={row.key}
        row={row}
        meta={metaOf(project, row.key)}
        selected={selection === row.key}
        tabbable={stop === row.key}
        onSelect={onSelect}
        onOpen={onOpen}
        onExpand={onExpand}
      >
        {row.expanded && (
          <ul className="tree-group" role="group">
            {rows.filter((r) => r.parent === row.key).map(item)}
          </ul>
        )}
      </TreeItem>
    )
  }

  return (
    <div className="explorer">
      {project.source === 'fixture' && (
        <p className="fixture-note">
          <span className="fixture-badge">Fixture</span> Built into the Studio. Nothing here is read from or saved to
          your files.
        </p>
      )}
      <ul className="tree" role="tree" aria-label="Project contents" onFocus={onFocus} onKeyDown={onKeyDown}>
        {rows.filter((r) => r.parent === null).map(item)}
      </ul>
    </div>
  )
}

interface TreeItemProps {
  readonly row: TreeRow
  readonly meta: string | null
  readonly selected: boolean
  readonly tabbable: boolean
  readonly onSelect: (key: SubjectKey) => void
  readonly onOpen: (key: SubjectKey) => void
  readonly onExpand: (key: SubjectKey, expanded: boolean) => void
  readonly children: ReactNode
}

/**
 * One row of the tree. The item is named by its label alone (`aria-labelledby`), not by its children's text, and
 * described by its kind, access or status. The click handlers sit on the row, not the item, so a click on a child
 * row never reaches its parent's.
 */
function TreeItem({ row, meta, selected, tabbable, onSelect, onOpen, onExpand, children }: TreeItemProps) {
  const labelId = domId('tree-label', row.key)
  const metaId = domId('tree-meta', row.key)
  return (
    <li
      className="tree-item"
      role="treeitem"
      id={treeItemId(row.key)}
      data-key={row.key}
      aria-level={row.level}
      aria-posinset={row.position}
      aria-setsize={row.setSize}
      aria-expanded={row.hasChildren ? row.expanded : undefined}
      aria-selected={selected}
      aria-labelledby={labelId}
      aria-describedby={meta === null ? undefined : metaId}
      tabIndex={tabbable ? 0 : -1}
    >
      <div className="tree-row" onClick={() => onSelect(row.key)} onDoubleClick={() => onOpen(row.key)}>
        {row.hasChildren ? (
          <span
            className="tree-twisty"
            aria-hidden="true"
            onClick={(event) => {
              event.stopPropagation()
              onExpand(row.key, !row.expanded)
            }}
            onDoubleClick={(event) => event.stopPropagation()}
          >
            {row.expanded ? '▾' : '▸'}
          </span>
        ) : (
          <span className="tree-twisty" aria-hidden="true" />
        )}
        <span className="tree-label" id={labelId}>
          {row.title}
        </span>
        {meta !== null && (
          <span className="tree-meta" id={metaId}>
            {meta}
          </span>
        )}
      </div>
      {children}
    </li>
  )
}

/** The subject key of the tree row an event came from (the item itself or anything inside it), if any. */
function rowKeyOf(target: EventTarget): SubjectKey | null {
  if (!(target instanceof Element)) return null
  const item = target.closest('[role="treeitem"]')
  const key = item?.getAttribute('data-key')
  return key ? (key as SubjectKey) : null
}

/** What the explorer says beside a row: a pack's access, a definition's kind and status; nothing for the project. */
function metaOf(project: StudioProject, key: SubjectKey): string | null {
  const subject = subjectOf(project, key)
  if (!subject) return null
  switch (subject.type) {
    case 'project':
      return null
    case 'pack':
      return packAccess(subject.pack)
    case 'definition': {
      const status = subject.definition.narrative ? ` · ${statusLabel(subject.definition.narrative.status)}` : ''
      return `${kindLabel(subject.definition)}${status}`
    }
  }
}
