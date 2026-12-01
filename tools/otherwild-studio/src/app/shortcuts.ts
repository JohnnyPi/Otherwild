/**
 * The Studio's keyboard shortcuts and the order of its regions, as pure functions (no React, no DOM; UX §11).
 *
 * Each shortcut has a scope:
 * - **anywhere:** wherever focus is in the Studio, even in a text field (Ctrl+S, F6, F1);
 * - **studio:** anywhere except while typing in a text field, where the keys keep their usual meaning (Alt+arrows
 *   move by word on some systems);
 * - **editor:** only while focus is in the active editor (its tab bar or its panel), and not while typing.
 *
 * Keys the browser keeps for itself (Ctrl+W, Ctrl+T, Ctrl+Tab) are never used. Ctrl+F stays the browser's find until
 * an editor has its own (VA.3). Keys that act on the focused control (the tree's arrows, a tab's Delete, a panel's
 * Escape) belong to that control; they are listed in the help but not matched here.
 */

export type ShortcutId = 'save' | 'help' | 'nextRegion' | 'previousRegion' | 'back' | 'forward' | 'parent'

export type ShortcutScope = 'anywhere' | 'studio' | 'editor'

/** A key press, as much of a `KeyboardEvent` as matching needs. */
export interface KeyPress {
  readonly key: string
  readonly ctrlKey: boolean
  readonly metaKey: boolean
  readonly altKey: boolean
  readonly shiftKey: boolean
}

/** Where focus is when the key is pressed. */
export interface KeyContext {
  /** In a text field (input, textarea, select or editable content). */
  readonly typing: boolean
  /** In the active editor: its tab bar or its panel. */
  readonly inEditor: boolean
}

interface Shortcut {
  readonly id: ShortcutId
  readonly scope: ShortcutScope
  readonly matches: (press: KeyPress) => boolean
}

const plain = (press: KeyPress) => !press.ctrlKey && !press.metaKey && !press.altKey
/** Ctrl, or ⌘ on a Mac, with nothing else but the key. */
const mod = (press: KeyPress) => (press.ctrlKey || press.metaKey) && !press.altKey && !press.shiftKey
/** Alt (Option) alone with the key. */
const alt = (press: KeyPress) => press.altKey && !press.ctrlKey && !press.metaKey && !press.shiftKey

const SHORTCUTS: readonly Shortcut[] = [
  { id: 'save', scope: 'anywhere', matches: (p) => mod(p) && p.key.toLowerCase() === 's' },
  { id: 'help', scope: 'anywhere', matches: (p) => plain(p) && !p.shiftKey && p.key === 'F1' },
  { id: 'nextRegion', scope: 'anywhere', matches: (p) => plain(p) && !p.shiftKey && p.key === 'F6' },
  { id: 'previousRegion', scope: 'anywhere', matches: (p) => plain(p) && p.shiftKey && p.key === 'F6' },
  { id: 'back', scope: 'studio', matches: (p) => alt(p) && p.key === 'ArrowLeft' },
  { id: 'forward', scope: 'studio', matches: (p) => alt(p) && p.key === 'ArrowRight' },
  { id: 'parent', scope: 'editor', matches: (p) => alt(p) && p.key === 'ArrowUp' },
]

/** The shortcut a key press means where focus is, or null. */
export function shortcutFor(press: KeyPress, context: KeyContext): ShortcutId | null {
  for (const shortcut of SHORTCUTS) {
    if (!shortcut.matches(press)) continue
    if (shortcut.scope !== 'anywhere' && context.typing) return null
    if (shortcut.scope === 'editor' && !context.inEditor) return null
    return shortcut.id
  }
  return null
}

/** One line of the shortcut help: the keys, where they work, and what they do. */
export interface ShortcutHelp {
  readonly keys: string
  readonly where: string
  readonly action: string
}

export const SHORTCUT_HELP: readonly ShortcutHelp[] = [
  { keys: 'Ctrl+S', where: 'Anywhere', action: 'Save the project (the sample project is a fixture: nothing is saved)' },
  { keys: 'F1', where: 'Anywhere', action: 'Show or hide this list' },
  { keys: 'F6 / Shift+F6', where: 'Anywhere', action: 'Move to the next or previous region' },
  { keys: 'Alt+← / Alt+→', where: 'Anywhere but a text field', action: 'Back / Forward' },
  { keys: 'Alt+↑', where: 'The editor', action: 'Open the level above (the breadcrumb before this one)' },
  { keys: '↑ ↓ Home End', where: 'Explorer', action: 'Move between rows' },
  { keys: '→ / ←', where: 'Explorer', action: 'Expand or go in / collapse or go up' },
  { keys: 'A letter', where: 'Explorer', action: 'Move to the next row starting with it' },
  { keys: 'Space / Enter', where: 'Explorer', action: 'Select (show in the inspector) / open in a tab' },
  { keys: '← → Home End', where: 'Tabs', action: 'Move between tabs' },
  { keys: 'Delete', where: 'Tabs', action: 'Close the focused tab' },
  { keys: 'Escape', where: 'A panel over the editor, this list', action: 'Close it and go back where you were' },
]

/** The regions F6 moves between, in the UX bible's focus order (shell, explorer, tabs, editor, inspector, problems). */
export const REGION_ORDER = ['topbar', 'workspaces', 'explorer', 'tabs', 'editor', 'inspector', 'problems'] as const

export type Region = (typeof REGION_ORDER)[number]

/**
 * The region F6 (`step` 1) or Shift+F6 (`step` -1) moves to from `current`, among those on the page now, wrapping
 * round. From outside every region, F6 starts at the first and Shift+F6 at the last.
 */
export function nextRegion(present: readonly Region[], current: Region | null, step: 1 | -1): Region | null {
  const shown = REGION_ORDER.filter((r) => present.includes(r))
  if (shown.length === 0) return null
  const index = current === null ? -1 : shown.indexOf(current)
  if (index < 0) return step === 1 ? shown[0] : shown[shown.length - 1]
  return shown[(index + step + shown.length) % shown.length]
}
