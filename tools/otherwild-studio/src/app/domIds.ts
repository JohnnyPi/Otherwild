import type { SubjectKey } from '../project/subjects'

/**
 * A DOM ID for a subject, unique per prefix. Each character outside [A-Za-z0-9-] becomes `_` and its code, so two
 * different keys never share an ID (`a:b` and `a.b` differ).
 */
export function domId(prefix: string, key: SubjectKey): string {
  return `${prefix}-${key.replace(/[^A-Za-z0-9-]/g, (c) => `_${c.charCodeAt(0).toString(16)}`)}`
}

/** The editor tab for a subject. */
export function tabId(key: SubjectKey): string {
  return domId('tab', key)
}

/** A subject's row in the explorer's tree. */
export function treeItemId(key: SubjectKey): string {
  return domId('tree', key)
}

/** The one tab panel, which shows the active tab's editor. */
export const EDITOR_PANEL_ID = 'editor-panel'

/** How far the editor panel is scrolled now (0 when there's no panel), to remember for the tab being left. */
export function editorScrollTop(): number {
  return document.getElementById(EDITOR_PANEL_ID)?.scrollTop ?? 0
}
