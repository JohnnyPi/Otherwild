/**
 * Focus helpers for the shell (VA.1-D; UX §11: focus follows shell, explorer, tabs, editor, inspector and problems,
 * and comes back to the invoker when something closes). They read the page, so they run in event handlers, never
 * during render. Regions are the elements marked `data-region`.
 */

import type { Region } from './shortcuts'
import { REGION_ORDER } from './shortcuts'

/** Whether focus was lost: it fell back to the page body (its control went away) or sits on a disabled control. */
export function focusLost(): boolean {
  const active = document.activeElement
  if (active === null || active === document.body) return true
  return active instanceof HTMLButtonElement && active.disabled
}

/** Focuses the element with this ID, if there is one. */
export function focusById(id: string): void {
  document.getElementById(id)?.focus()
}

/** The element of a region, if it is on the page now. */
function regionElement(region: Region): HTMLElement | null {
  return document.querySelector<HTMLElement>(`[data-region="${region}"]`)
}

/** The regions on the page now, in focus order. */
export function presentRegions(): readonly Region[] {
  return REGION_ORDER.filter((region) => regionElement(region) !== null)
}

/** The region focus is in (the innermost one), or null. */
export function currentRegion(): Region | null {
  const active = document.activeElement
  const name = active?.closest('[data-region]')?.getAttribute('data-region')
  return REGION_ORDER.find((region) => region === name) ?? null
}

// where focus lands in a region, best first: the tree's row in the tab order, the active tab, the current workspace,
// the first working button, then anything in the tab order
const ENTRIES = [
  '[role="treeitem"][tabindex="0"]',
  '[role="tab"][tabindex="0"]',
  '[aria-current="page"]',
  'button:not([disabled])',
  '[tabindex="0"]',
]

/**
 * Moves focus into a region: onto the region itself when it is in the tab order (the editor panel), otherwise onto its
 * best entry, otherwise onto the region (docks can take focus for this).
 */
export function focusRegion(region: Region): void {
  const element = regionElement(region)
  if (!element) return
  if (element.getAttribute('tabindex') === '0') {
    element.focus()
    return
  }
  for (const selector of ENTRIES) {
    const entry = element.querySelector<HTMLElement>(selector)
    if (entry) {
      entry.focus()
      return
    }
  }
  element.focus()
}

/** Puts focus on the active tab, or into the editor when no tab is open. */
export function focusEditor(): void {
  const tab = document.querySelector<HTMLElement>('[role="tab"][aria-selected="true"]')
  if (tab) tab.focus()
  else focusRegion('editor')
}

/** Whether a key press comes from a text field, where only the "anywhere" shortcuts apply. */
export function isTyping(target: EventTarget | null): boolean {
  return (
    target instanceof Element &&
    target.closest('input, textarea, select, [contenteditable=""], [contenteditable="true"]') !== null
  )
}

/** Whether a key press comes from the active editor: its tab bar or its panel. */
export function isInEditor(target: EventTarget | null): boolean {
  return target instanceof Element && target.closest('[data-region="editor"], [data-region="tabs"]') !== null
}
