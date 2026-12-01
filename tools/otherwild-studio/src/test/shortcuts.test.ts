import { describe, expect, it } from 'vitest'
import type { KeyContext, KeyPress } from '../app/shortcuts'
import { nextRegion, SHORTCUT_HELP, shortcutFor } from '../app/shortcuts'

const press = (key: string, held: Partial<Omit<KeyPress, 'key'>> = {}): KeyPress => ({
  key,
  ctrlKey: false,
  metaKey: false,
  altKey: false,
  shiftKey: false,
  ...held,
})

const elsewhere: KeyContext = { typing: false, inEditor: false }
const inEditor: KeyContext = { typing: false, inEditor: true }
const typing: KeyContext = { typing: true, inEditor: true }

describe('the Studio shortcuts', () => {
  it('saves with Ctrl+S or ⌘S anywhere, even while typing', () => {
    expect(shortcutFor(press('s', { ctrlKey: true }), elsewhere)).toBe('save')
    expect(shortcutFor(press('S', { metaKey: true }), typing)).toBe('save')
    expect(shortcutFor(press('s', { ctrlKey: true, shiftKey: true }), elsewhere)).toBeNull()
    expect(shortcutFor(press('s'), elsewhere)).toBeNull()
  })

  it('moves between regions with F6 and Shift+F6, and shows the list with F1', () => {
    expect(shortcutFor(press('F6'), typing)).toBe('nextRegion')
    expect(shortcutFor(press('F6', { shiftKey: true }), elsewhere)).toBe('previousRegion')
    expect(shortcutFor(press('F1'), elsewhere)).toBe('help')
  })

  it('goes Back and Forward with Alt and the arrows, but not while typing', () => {
    expect(shortcutFor(press('ArrowLeft', { altKey: true }), elsewhere)).toBe('back')
    expect(shortcutFor(press('ArrowRight', { altKey: true }), inEditor)).toBe('forward')
    expect(shortcutFor(press('ArrowLeft', { altKey: true }), typing)).toBeNull()
    expect(shortcutFor(press('ArrowLeft', { altKey: true, ctrlKey: true }), elsewhere)).toBeNull()
    expect(shortcutFor(press('ArrowLeft'), elsewhere)).toBeNull()
  })

  it('opens the level above with Alt+↑ only in the editor', () => {
    expect(shortcutFor(press('ArrowUp', { altKey: true }), inEditor)).toBe('parent')
    expect(shortcutFor(press('ArrowUp', { altKey: true }), elsewhere)).toBeNull()
    expect(shortcutFor(press('ArrowUp', { altKey: true }), typing)).toBeNull()
  })

  it('leaves the browser its own keys, and lists every shortcut in the help', () => {
    for (const key of ['w', 't', 'f', 'Tab']) expect(shortcutFor(press(key, { ctrlKey: true }), elsewhere)).toBeNull()
    const keys = SHORTCUT_HELP.map((line) => line.keys)
    for (const listed of ['Ctrl+S', 'F1', 'F6 / Shift+F6', 'Alt+← / Alt+→', 'Alt+↑', 'Delete', 'Escape']) {
      expect(keys).toContain(listed)
    }
  })
})

describe('moving between regions', () => {
  const wide = ['topbar', 'workspaces', 'explorer', 'tabs', 'editor', 'inspector', 'problems'] as const

  it('follows the focus order and wraps round', () => {
    expect(nextRegion(wide, 'explorer', 1)).toBe('tabs')
    expect(nextRegion(wide, 'problems', 1)).toBe('topbar')
    expect(nextRegion(wide, 'topbar', -1)).toBe('problems')
  })

  it('skips regions that are not on the page, and starts at an end from outside', () => {
    const compact = ['topbar', 'workspaces', 'editor', 'problems'] as const
    expect(nextRegion(compact, 'workspaces', 1)).toBe('editor')
    expect(nextRegion(compact, null, 1)).toBe('topbar')
    expect(nextRegion(compact, null, -1)).toBe('problems')
    expect(nextRegion([], null, 1)).toBeNull()
  })
})
