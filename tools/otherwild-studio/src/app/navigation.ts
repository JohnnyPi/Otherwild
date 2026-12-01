/**
 * The editor's tabs and history, as pure functions (no React; UX §2.2):
 *
 * - A tab is keyed by its subject's identity, so opening an open subject focuses its tab instead of opening another.
 * - Selecting is not navigating: it changes what the inspector shows, and nothing goes into the history.
 * - Opening, switching tabs, Back and Forward are navigations. Each remembers the place being left (tab, selection
 *   and scroll), and Back or Forward puts it back exactly, reopening its tab if it was closed.
 * - Closing a tab never touches the project. Closing the active tab leaves its place like a navigation does, so
 *   Back reopens it.
 * - Back and Forward skip places whose subject has left the project ("where valid"), and places on the tab that is
 *   already showing.
 */

import type { StudioProject } from '../project/model'
import type { SubjectKey } from '../project/subjects'
import { subjectOf } from '../project/subjects'

/** A tab, or a place in the history: a subject, what was selected while it was open, and how far it was scrolled. */
export interface Place {
  readonly key: SubjectKey
  readonly selection: SubjectKey | null
  readonly scroll: number
}

export interface EditorView {
  /** The open tabs, left to right. */
  readonly tabs: readonly Place[]
  /** The active tab's key, or null when no tab is open. */
  readonly active: SubjectKey | null
  /** What is selected while no tab is open. */
  readonly looseSelection: SubjectKey | null
  /** Places to go back to, the most recent last. */
  readonly back: readonly Place[]
  /** Places to go forward to, the nearest last. */
  readonly forward: readonly Place[]
  /** Counts the navigations that put a place back, so the editor knows to restore its scroll. */
  readonly restored: number
}

/** The most places Back (or Forward) keeps. */
export const HISTORY_LIMIT = 50

export const emptyView: EditorView = {
  tabs: [],
  active: null,
  looseSelection: null,
  back: [],
  forward: [],
  restored: 0,
}

/**
 * A navigation. `scrollTop` is the active editor's scroll position as the action is dispatched; it is kept with
 * the tab being left, so coming back to it scrolls to where it was.
 */
export type NavAction =
  | { readonly type: 'select'; readonly key: SubjectKey | null }
  | { readonly type: 'open'; readonly key: SubjectKey; readonly scrollTop?: number }
  | { readonly type: 'activate'; readonly key: SubjectKey; readonly scrollTop?: number }
  | { readonly type: 'close'; readonly key: SubjectKey; readonly scrollTop?: number }
  | { readonly type: 'back'; readonly scrollTop?: number }
  | { readonly type: 'forward'; readonly scrollTop?: number }

/** A navigation as the explorer, inspector and editor send it, before the shell adds the scroll position. */
export type NavCommand =
  | { readonly type: 'select'; readonly key: SubjectKey | null }
  | { readonly type: 'open' | 'activate' | 'close'; readonly key: SubjectKey }
  | { readonly type: 'back' | 'forward' }

export function withScroll(command: NavCommand, scrollTop: number): NavAction {
  switch (command.type) {
    case 'select':
      return { type: 'select', key: command.key }
    case 'open':
      return { type: 'open', key: command.key, scrollTop }
    case 'activate':
      return { type: 'activate', key: command.key, scrollTop }
    case 'close':
      return { type: 'close', key: command.key, scrollTop }
    case 'back':
      return { type: 'back', scrollTop }
    case 'forward':
      return { type: 'forward', scrollTop }
  }
}

export function activeTab(view: EditorView): Place | null {
  return view.tabs.find((t) => t.key === view.active) ?? null
}

/** What the inspector shows: the active tab's selection, or the loose selection when no tab is open. */
export function selectionOf(view: EditorView): SubjectKey | null {
  const tab = activeTab(view)
  return tab ? tab.selection : view.looseSelection
}

/** The tab that becomes active when this one closes: the one to its right, else the one to its left. */
export function activeAfterClose(view: EditorView, key: SubjectKey): SubjectKey | null {
  if (view.active !== key) return view.active
  const index = view.tabs.findIndex((t) => t.key === key)
  if (index < 0) return view.active
  return view.tabs[index + 1]?.key ?? view.tabs[index - 1]?.key ?? null
}

export function navigate(view: EditorView, action: NavAction, project: StudioProject): EditorView {
  switch (action.type) {
    case 'select':
      if (action.key !== null && !subjectOf(project, action.key)) return view
      return withSelection(view, action.key)
    case 'open':
      return open(remember(view, action.scrollTop), action.key, project)
    case 'activate':
      return activate(remember(view, action.scrollTop), action.key)
    case 'close':
      return close(remember(view, action.scrollTop), action.key)
    case 'back':
      return travel(remember(view, action.scrollTop), 'back', project)
    case 'forward':
      return travel(remember(view, action.scrollTop), 'forward', project)
  }
}

/** Keeps the active tab's scroll position, as the action reported it. */
function remember(view: EditorView, scrollTop: number | undefined): EditorView {
  const tab = activeTab(view)
  if (!tab || scrollTop === undefined || tab.scroll === scrollTop) return view
  return { ...view, tabs: replace(view.tabs, { ...tab, scroll: scrollTop }) }
}

function withSelection(view: EditorView, key: SubjectKey | null): EditorView {
  const tab = activeTab(view)
  if (!tab) return view.looseSelection === key ? view : { ...view, looseSelection: key }
  return tab.selection === key ? view : { ...view, tabs: replace(view.tabs, { ...tab, selection: key }) }
}

function open(view: EditorView, key: SubjectKey, project: StudioProject): EditorView {
  if (!subjectOf(project, key)) return view
  // opening the active tab's own subject only selects it
  if (view.active === key) return withSelection(view, key)
  const existing = view.tabs.find((t) => t.key === key)
  const tabs = existing
    ? replace(view.tabs, { ...existing, selection: key })
    : insertAfterActive(view, { key, selection: key, scroll: 0 })
  return {
    ...view,
    tabs,
    active: key,
    back: pushPlace(view.back, activeTab(view)),
    forward: [],
    restored: view.restored + 1,
  }
}

function activate(view: EditorView, key: SubjectKey): EditorView {
  if (view.active === key || !view.tabs.some((t) => t.key === key)) return view
  return {
    ...view,
    active: key,
    back: pushPlace(view.back, activeTab(view)),
    forward: [],
    restored: view.restored + 1,
  }
}

function close(view: EditorView, key: SubjectKey): EditorView {
  const closing = view.tabs.find((t) => t.key === key)
  if (!closing) return view
  const active = activeAfterClose(view, key)
  const tabs = view.tabs.filter((t) => t.key !== key)
  // with no tab left, what was selected stays selected
  const looseSelection = tabs.length === 0 ? closing.selection : view.looseSelection
  if (view.active !== key) return { ...view, tabs, looseSelection }
  // closing the active tab leaves its place, so Back reopens it as it was
  return {
    ...view,
    tabs,
    active,
    looseSelection,
    back: pushPlace(view.back, closing),
    forward: [],
    restored: view.restored + 1,
  }
}

function travel(view: EditorView, direction: 'back' | 'forward', project: StudioProject): EditorView {
  const from = direction === 'back' ? view.back : view.forward
  const to = direction === 'back' ? view.forward : view.back
  // dropped on the way: places whose subject has left the project, and places on the tab already showing
  let index = from.length - 1
  while (index >= 0 && (from[index].key === view.active || !subjectOf(project, from[index].key))) index--
  if (index < 0) {
    if (from.length === 0) return view
    return direction === 'back' ? { ...view, back: [] } : { ...view, forward: [] }
  }

  const place = from[index]
  const selection = place.selection !== null && subjectOf(project, place.selection) ? place.selection : place.key
  const restoredTab: Place = { key: place.key, selection, scroll: place.scroll }
  const existing = view.tabs.some((t) => t.key === place.key)
  const tabs = existing ? replace(view.tabs, restoredTab) : insertAfterActive(view, restoredTab)
  const remaining = from.slice(0, index)
  const left = pushPlace(to, activeTab(view))
  return {
    ...view,
    tabs,
    active: place.key,
    back: direction === 'back' ? remaining : left,
    forward: direction === 'back' ? left : remaining,
    restored: view.restored + 1,
  }
}

function replace(tabs: readonly Place[], tab: Place): readonly Place[] {
  return tabs.map((t) => (t.key === tab.key ? tab : t))
}

function insertAfterActive(view: EditorView, tab: Place): readonly Place[] {
  const index = view.tabs.findIndex((t) => t.key === view.active)
  if (index < 0) return [...view.tabs, tab]
  return [...view.tabs.slice(0, index + 1), tab, ...view.tabs.slice(index + 1)]
}

/** Adds a place to a history stack: the same subject twice in a row keeps only the later, and the stack is capped. */
function pushPlace(stack: readonly Place[], place: Place | null): readonly Place[] {
  if (!place) return stack
  const top = stack[stack.length - 1]
  const kept = top && top.key === place.key ? stack.slice(0, -1) : stack
  return [...kept, place].slice(-HISTORY_LIMIT)
}
