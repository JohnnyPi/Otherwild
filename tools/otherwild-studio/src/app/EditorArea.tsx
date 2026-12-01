import { useLayoutEffect, useRef } from 'react'
import type { KeyboardEvent } from 'react'
import type { StudioProject } from '../project/model'
import type { SubjectKey } from '../project/subjects'
import { subjectOf, titleOf } from '../project/subjects'
import { EDITOR_PANEL_ID, tabId } from './domIds'
import type { EditorView, NavCommand } from './navigation'
import { activeAfterClose, activeTab, selectionOf } from './navigation'
import { SubjectEditor } from './SubjectEditor'

export interface EditorAreaProps {
  readonly project: StudioProject
  readonly view: EditorView
  /** Sends a navigation; the shell adds the panel's scroll position. */
  readonly onCommand: (command: NavCommand) => void
  readonly onCloseProject: () => void
}

/**
 * The central editor (UX §3.1): Back and Forward, the open tabs, and the active tab's editor. Tabs follow the ARIA
 * tabs pattern: the arrow keys, Home and End move between them, and Delete closes the focused one. The close (×)
 * buttons are for the mouse, so they are left out of the tab order and the accessibility tree.
 */
export function EditorArea({ project, view, onCommand, onCloseProject }: EditorAreaProps) {
  const panelRef = useRef<HTMLDivElement>(null)
  const tab = activeTab(view)
  const subject = tab ? subjectOf(project, tab.key) : null
  const restoreTo = tab?.scroll ?? 0

  // put a tab's scroll back whenever a navigation brings it (or another place on it) back, and bring the tab itself
  // into view when the tab list overflows (jsdom has no scrollIntoView, hence the optional call)
  useLayoutEffect(() => {
    if (panelRef.current) panelRef.current.scrollTop = restoreTo
    const active = view.active ? document.getElementById(tabId(view.active)) : null
    active?.scrollIntoView?.({ block: 'nearest', inline: 'nearest' })
  }, [view.active, view.restored, restoreTo])

  const onTabKeyDown = (event: KeyboardEvent<HTMLButtonElement>, key: SubjectKey) => {
    const keys = view.tabs.map((t) => t.key)
    const index = keys.indexOf(key)
    let next: SubjectKey | null | undefined
    switch (event.key) {
      case 'ArrowRight':
        next = keys[(index + 1) % keys.length]
        break
      case 'ArrowLeft':
        next = keys[(index - 1 + keys.length) % keys.length]
        break
      case 'Home':
        next = keys[0]
        break
      case 'End':
        next = keys[keys.length - 1]
        break
      case 'Delete': {
        event.preventDefault()
        // focus moves first, to the tab that will be active (or the panel), while it is still on the page
        const after = view.active === key ? activeAfterClose(view, key) : view.active
        focusTabOrPanel(after)
        onCommand({ type: 'close', key })
        return
      }
      default:
        return
    }
    event.preventDefault()
    if (next && next !== key) {
      focusTabOrPanel(next)
      onCommand({ type: 'activate', key: next })
    }
  }

  return (
    <>
      <div className="editor-tabbar">
        <div className="history-buttons" role="group" aria-label="History">
          <button type="button" disabled={view.back.length === 0} onClick={() => onCommand({ type: 'back' })}>
            <span aria-hidden="true">← </span>Back
          </button>
          <button type="button" disabled={view.forward.length === 0} onClick={() => onCommand({ type: 'forward' })}>
            Forward<span aria-hidden="true"> →</span>
          </button>
        </div>
        <div className="tablist" role="tablist" aria-label="Open editors">
          {view.tabs.map((t) => {
            const selected = t.key === view.active
            const title = titleOf(project, t.key)
            return (
              <div key={t.key} className={selected ? 'tab tab--active' : 'tab'} role="presentation">
                <button
                  type="button"
                  role="tab"
                  id={tabId(t.key)}
                  className="tab-button"
                  aria-selected={selected}
                  aria-controls={EDITOR_PANEL_ID}
                  aria-keyshortcuts="Delete"
                  tabIndex={selected ? 0 : -1}
                  onClick={() => onCommand({ type: 'activate', key: t.key })}
                  onKeyDown={(event) => onTabKeyDown(event, t.key)}
                >
                  {title}
                </button>
                <button
                  type="button"
                  className="tab-close"
                  tabIndex={-1}
                  aria-hidden="true"
                  title={`Close ${title} (Delete)`}
                  onClick={() => onCommand({ type: 'close', key: t.key })}
                >
                  ×
                </button>
              </div>
            )
          })}
        </div>
      </div>
      <div
        ref={panelRef}
        className="editor-panel"
        id={EDITOR_PANEL_ID}
        role={tab ? 'tabpanel' : undefined}
        aria-labelledby={tab ? tabId(tab.key) : undefined}
        tabIndex={0}
      >
        {subject ? (
          <SubjectEditor
            key={subject.key}
            project={project}
            subject={subject}
            selection={selectionOf(view)}
            onSelect={(key) => onCommand({ type: 'select', key })}
            onOpen={(key) => onCommand({ type: 'open', key })}
            onCloseProject={onCloseProject}
          />
        ) : (
          <p className="empty-note">
            No editor is open. Double-click something in the explorer, or select it and choose Open in the inspector.
          </p>
        )}
      </div>
    </>
  )
}

function focusTabOrPanel(key: SubjectKey | null): void {
  const target = document.getElementById(key ? tabId(key) : EDITOR_PANEL_ID)
  target?.focus()
}
