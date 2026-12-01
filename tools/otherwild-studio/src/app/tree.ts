/**
 * The explorer's tree, as pure functions (no React; the WAI-ARIA tree view pattern, UX §11):
 *
 * - The rows are the project, its packs and each pack's definitions, in explorer order, leaving out the children of
 *   collapsed rows. Each row knows its level, its place among its siblings and whether it is expanded.
 * - The keys: Up and Down move to the previous and next row, Home and End to the first and last. Right expands a
 *   collapsed row, or moves into an expanded one; Left collapses an expanded row, or moves to its parent. A letter
 *   moves to the next row whose title starts with it.
 * - Moving is not selecting: focus and selection stay apart, as with the mouse. Space selects the focused row (the
 *   inspector shows it); Enter opens it in a tab.
 */

import type { StudioProject } from '../project/model'
import type { SubjectKey } from '../project/subjects'
import { definitionKey, packKey, PROJECT_KEY, trail } from '../project/subjects'

export interface TreeRow {
  readonly key: SubjectKey
  readonly title: string
  /** 1 for the project, 2 for a pack, 3 for a definition (`aria-level`). */
  readonly level: number
  readonly parent: SubjectKey | null
  readonly hasChildren: boolean
  /** Whether its children are shown; false for a row without children. */
  readonly expanded: boolean
  /** Its place among its siblings, from 1 (`aria-posinset`), and how many siblings there are (`aria-setsize`). */
  readonly position: number
  readonly setSize: number
}

/** The rows shown, in order, with the children of collapsed rows left out. */
export function treeRows(project: StudioProject, collapsed: readonly SubjectKey[]): readonly TreeRow[] {
  const shut = new Set(collapsed)
  const projectOpen = !shut.has(PROJECT_KEY)
  const rows: TreeRow[] = [
    {
      key: PROJECT_KEY,
      title: project.name,
      level: 1,
      parent: null,
      hasChildren: project.packs.length > 0,
      expanded: project.packs.length > 0 && projectOpen,
      position: 1,
      setSize: 1,
    },
  ]
  if (!projectOpen) return rows
  project.packs.forEach((pack, p) => {
    const key = packKey(pack.id)
    const open = pack.definitions.length > 0 && !shut.has(key)
    rows.push({
      key,
      title: pack.name,
      level: 2,
      parent: PROJECT_KEY,
      hasChildren: pack.definitions.length > 0,
      expanded: open,
      position: p + 1,
      setSize: project.packs.length,
    })
    if (!open) return
    pack.definitions.forEach((definition, d) => {
      rows.push({
        key: definitionKey(definition.id),
        title: definition.title,
        level: 3,
        parent: key,
        hasChildren: false,
        expanded: false,
        position: d + 1,
        setSize: pack.definitions.length,
      })
    })
  })
  return rows
}

/** What a key does in the tree: move focus, expand or collapse a row, select it or open it. */
export type TreeMove =
  | { readonly type: 'focus'; readonly key: SubjectKey }
  | { readonly type: 'expand'; readonly key: SubjectKey }
  | { readonly type: 'collapse'; readonly key: SubjectKey }
  | { readonly type: 'select'; readonly key: SubjectKey }
  | { readonly type: 'open'; readonly key: SubjectKey }

/**
 * What pressing `key` (a `KeyboardEvent.key`) does with focus on the row `current`, or null when the tree has no use
 * for it (the caller then leaves the key alone). Keys with Ctrl, Alt or Meta held are the shortcuts' business, not
 * the tree's; the caller doesn't pass them here.
 */
export function treeMove(rows: readonly TreeRow[], current: SubjectKey, key: string): TreeMove | null {
  const index = rows.findIndex((r) => r.key === current)
  if (index < 0) return null
  const row = rows[index]
  switch (key) {
    case 'ArrowDown':
      return index + 1 < rows.length ? { type: 'focus', key: rows[index + 1].key } : null
    case 'ArrowUp':
      return index > 0 ? { type: 'focus', key: rows[index - 1].key } : null
    case 'Home':
      return index > 0 ? { type: 'focus', key: rows[0].key } : null
    case 'End':
      return index < rows.length - 1 ? { type: 'focus', key: rows[rows.length - 1].key } : null
    case 'ArrowRight':
      if (!row.hasChildren) return null
      if (!row.expanded) return { type: 'expand', key: row.key }
      return { type: 'focus', key: rows[index + 1].key }
    case 'ArrowLeft':
      if (row.expanded) return { type: 'collapse', key: row.key }
      return row.parent ? { type: 'focus', key: row.parent } : null
    case 'Enter':
      return { type: 'open', key: row.key }
    case ' ':
      return { type: 'select', key: row.key }
    default:
      return typeAhead(rows, index, key)
  }
}

/** A printable character moves to the next row (after this one, wrapping round) whose title starts with it. */
function typeAhead(rows: readonly TreeRow[], index: number, key: string): TreeMove | null {
  if ([...key].length !== 1 || key.trim() === '') return null
  const letter = key.toLocaleLowerCase()
  for (let step = 1; step < rows.length; step++) {
    const row = rows[(index + step) % rows.length]
    if (row.title.toLocaleLowerCase().startsWith(letter)) return { type: 'focus', key: row.key }
  }
  return null
}

/**
 * The one row in the tab order (roving tabindex): the row last focused if it's still shown, otherwise the selection,
 * otherwise the nearest shown row above the selection, otherwise the first row.
 */
export function tabStop(
  rows: readonly TreeRow[],
  project: StudioProject,
  focused: SubjectKey | null,
  selection: SubjectKey | null,
): SubjectKey | null {
  const shown = new Set(rows.map((r) => r.key))
  if (focused !== null && shown.has(focused)) return focused
  if (selection !== null) {
    const above = [...trail(project, selection)].reverse()
    const found = above.find((key) => shown.has(key))
    if (found) return found
  }
  return rows[0]?.key ?? null
}
