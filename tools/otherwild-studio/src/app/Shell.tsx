import { useEffect, useReducer, useRef, useState, useSyncExternalStore } from 'react'
import type { KeyboardEvent, ReactNode } from 'react'
import { flushSync } from 'react-dom'
import type { StudioProject } from '../project/model'
import { SAMPLE_PROJECT } from '../project/sampleProject'
import type { SubjectKey } from '../project/subjects'
import { titleOf, trail } from '../project/subjects'
import { editorScrollTop } from './domIds'
import { EditorArea } from './EditorArea'
import { ErrorBoundary } from './ErrorBoundary'
import { Explorer } from './Explorer'
import { FEATURES } from './features'
import type { Features } from './features'
import {
  currentRegion,
  focusById,
  focusEditor,
  focusLost,
  focusRegion,
  isInEditor,
  isTyping,
  presentRegions,
} from './focus'
import { Inspector } from './Inspector'
import { layoutFor, WIDE_FROM } from './layout'
import type { LayoutMode } from './layout'
import { selectionOf, withScroll } from './navigation'
import type { NavCommand } from './navigation'
import { editorVisible, initialShell, placement, shellReducer } from './shellState'
import type { Placement, ShellAction, SidePanel, Surface } from './shellState'
import { nextRegion, SHORTCUT_HELP, shortcutFor } from './shortcuts'
import type { ShortcutId } from './shortcuts'
import { plannedLabel, workspaceById, WORKSPACES } from './workspaces'

/**
 * The application shell (UX §3): top bar, workspace navigation, explorer, editor, inspector, problems and status
 * line, each a labelled landmark. Wide windows dock all three columns; intermediate ones open a side panel over the
 * editor (one can be pinned); compact ones show one surface at a time (VA.1-B). The editor has tabs and Back and
 * Forward, and the built-in sample project can be opened to try them, always labelled as a fixture (VA.1-C).
 *
 * Keyboard and focus (VA.1-D): F6 moves between the regions; shortcuts are scoped (`shortcuts.ts`); whenever an action
 * takes away the control that had focus (a closed tab or panel, an opened overlay item, a disabled Back), focus goes
 * to the active tab or back to the control that opened the panel. Each region has its own error boundary. Real
 * projects arrive with the content repository (VA.2) and saving with project safety (VA.5).
 */
export interface ShellProps {
  /** The width to lay out for. Left out, the window's width is used (tests pass one). */
  readonly width?: number
  /** What this build offers. Left out, the build's own flags (`features.ts`). */
  readonly features?: Features
}

function subscribeToResize(onChange: () => void): () => void {
  window.addEventListener('resize', onChange)
  return () => window.removeEventListener('resize', onChange)
}

const windowWidth = (): number => window.innerWidth
const unmeasuredWidth = (): number => WIDE_FROM

const toggleId = (panel: SidePanel) => `toggle-${panel}`
const SHORTCUTS_BUTTON_ID = 'shortcuts-button'
const SHORTCUT_HELP_ID = 'shortcut-help'

/** What Ctrl+S says: nothing is ever saved before VA.5. */
function saveMessage(project: StudioProject | null): string {
  if (project === null) return 'Ctrl+S: nothing to save. No project is open.'
  if (project.source === 'fixture') return 'Ctrl+S: nothing was saved. The sample project is a fixture.'
  return 'Ctrl+S: saving comes with project safety (VA.5). Nothing was saved.'
}

export function Shell({ width, features = FEATURES }: ShellProps) {
  const measured = useSyncExternalStore(subscribeToResize, windowWidth, unmeasuredWidth)
  const mode = layoutFor(width ?? measured)
  const [state, dispatch] = useReducer(shellReducer, initialShell)
  const workspace = workspaceById(state.workspace)
  const project = state.project
  const selection = selectionOf(state.view)
  const [announcement, setAnnouncement] = useState({ text: '', count: 0 })
  const [helpOpen, setHelpOpen] = useState(false)
  const helpInvoker = useRef<HTMLElement | null>(null)

  // dispatches at once, so the page is up to date, then rescues focus if its control went away or was disabled
  const act = (action: ShellAction) => {
    flushSync(() => dispatch(action))
    if (focusLost()) focusEditor()
  }
  const command = (c: NavCommand) => act({ type: 'navigate', action: withScroll(c, editorScrollTop()) })
  const select = (key: SubjectKey) => command({ type: 'select', key })
  const open = (key: SubjectKey) => command({ type: 'open', key })
  const closeProject = () => act({ type: 'closeProject' })
  const expand = (key: SubjectKey, expanded: boolean) => act({ type: 'setExpanded', key, expanded })

  /** Opens a side panel over the editor and moves focus into it; a docked panel toggles in place. */
  const togglePanel = (panel: SidePanel) => {
    flushSync(() => dispatch({ type: 'togglePanel', panel, mode }))
    if (document.getElementById(panel)?.classList.contains('dock--overlay')) focusRegion(panel)
    else if (focusLost()) focusById(toggleId(panel))
  }
  /** Closes the panel open over the editor, and gives focus back to its toggle in the top bar. */
  const closeOverlay = (panel: SidePanel) => {
    flushSync(() => dispatch({ type: 'closeOverlay' }))
    focusById(toggleId(panel))
  }

  const announce = (text: string) => setAnnouncement((a) => ({ text, count: a.count + 1 }))
  const openHelp = () => {
    helpInvoker.current = document.activeElement instanceof HTMLElement ? document.activeElement : null
    flushSync(() => setHelpOpen(true))
    focusById(SHORTCUT_HELP_ID)
  }
  /** Closes the shortcut list and gives focus back to what had it when the list opened. */
  const closeHelp = () => {
    const back = helpInvoker.current
    flushSync(() => setHelpOpen(false))
    if (back?.isConnected) back.focus()
    else focusById(SHORTCUTS_BUTTON_ID)
  }

  const runShortcut = (id: ShortcutId) => {
    switch (id) {
      case 'save':
        announce(saveMessage(project))
        break
      case 'help':
        if (helpOpen) closeHelp()
        else openHelp()
        break
      case 'nextRegion':
      case 'previousRegion': {
        const next = nextRegion(presentRegions(), currentRegion(), id === 'nextRegion' ? 1 : -1)
        if (next !== null) focusRegion(next)
        break
      }
      case 'back':
      case 'forward':
        if (project) command({ type: id })
        break
      case 'parent': {
        const active = state.view.active
        const steps = project && active ? trail(project, active) : []
        if (steps.length >= 2) command({ type: 'open', key: steps[steps.length - 2] })
        break
      }
    }
  }

  // one listener for the shortcuts, on the window so they work wherever focus is (even on the page itself); controls
  // that use a key themselves (the tree, the tabs, a panel's Escape) mark it handled first. Re-subscribed after each
  // render, so it always sees the current state.
  useEffect(() => {
    const onKeyDown = (event: globalThis.KeyboardEvent) => {
      if (event.defaultPrevented) return
      const id = shortcutFor(event, { typing: isTyping(event.target), inEditor: isInEditor(event.target) })
      if (id === null) return
      event.preventDefault()
      runShortcut(id)
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  })
  const explorer = placement(state, mode, 'explorer')
  const inspector = placement(state, mode, 'inspector')
  const available = WORKSPACES.filter((w) => w.available)
  const planned = WORKSPACES.filter((w) => !w.available)

  return (
    <div className={`shell shell--${mode}`} data-layout={mode}>
      <header className="shell-topbar" data-region="topbar">
        <span className="shell-brand">Otherwild Studio</span>
        {project ? (
          <span className="shell-project">
            {project.name}
            {project.source === 'fixture' && <span className="fixture-badge">Fixture</span>}
          </span>
        ) : (
          <span className="shell-project">No project open</span>
        )}
        {mode !== 'compact' && (
          <div className="shell-panel-toggles" role="group" aria-label="Side panels">
            <PanelToggle panel="explorer" label="Explorer" shown={explorer} onToggle={togglePanel} />
            <PanelToggle panel="inspector" label="Inspector" shown={inspector} onToggle={togglePanel} />
          </div>
        )}
        <button
          type="button"
          id={SHORTCUTS_BUTTON_ID}
          className="shortcuts-button"
          aria-expanded={helpOpen}
          aria-controls={SHORTCUT_HELP_ID}
          aria-keyshortcuts="F1"
          onClick={() => (helpOpen ? closeHelp() : openHelp())}
        >
          Shortcuts
        </button>
        <span className="shell-save" role="status">
          {project?.source === 'fixture' ? 'Fixture: nothing is saved' : 'Nothing to save'}
        </span>
      </header>

      {helpOpen && (
        <section
          id={SHORTCUT_HELP_ID}
          className="shortcut-help"
          aria-label="Keyboard shortcuts"
          tabIndex={-1}
          onKeyDown={(event) => {
            if (event.key !== 'Escape') return
            event.preventDefault()
            closeHelp()
          }}
        >
          <div className="shortcut-help-header">
            <h2 className="shortcut-help-title">Keyboard shortcuts</h2>
            <button type="button" onClick={closeHelp}>
              Close
            </button>
          </div>
          <table className="shortcut-table">
            <thead>
              <tr>
                <th scope="col">Keys</th>
                <th scope="col">Where</th>
                <th scope="col">What it does</th>
              </tr>
            </thead>
            <tbody>
              {SHORTCUT_HELP.map((line) => (
                <tr key={line.keys}>
                  <th scope="row">
                    <kbd>{line.keys}</kbd>
                  </th>
                  <td>{line.where}</td>
                  <td>{line.action}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <p className="empty-note">On a Mac, ⌘ works for Ctrl, and Option for Alt.</p>
        </section>
      )}

      <nav className="shell-workspaces" aria-label="Workspaces" data-region="workspaces">
        <ul className="workspace-list">
          {available.map((w) => (
            <li key={w.id}>
              <button
                type="button"
                className="workspace-button"
                aria-current={w.id === state.workspace ? 'page' : undefined}
                onClick={() => dispatch({ type: 'selectWorkspace', workspace: w.id })}
              >
                {w.title}
              </button>
            </li>
          ))}
        </ul>
        <span className="workspace-planned-heading" id="planned-workspaces">
          Planned
        </span>
        <ul className="workspace-list workspace-list--planned" aria-labelledby="planned-workspaces">
          {planned.map((w) => (
            <li key={w.id} className="workspace-planned">
              <span className="workspace-planned-title">{w.title}</span>
              <span className="workspace-planned-status">{plannedLabel(w)}</span>
            </li>
          ))}
        </ul>
      </nav>

      {mode === 'compact' && (
        <div className="shell-surfaces" role="group" aria-label="Surface">
          {(['explorer', 'editor', 'inspector'] as const).map((surface) => (
            <button
              key={surface}
              type="button"
              className="surface-button"
              aria-pressed={state.surface === surface}
              onClick={() => dispatch({ type: 'showSurface', surface })}
            >
              {surfaceName(surface)}
            </button>
          ))}
        </div>
      )}

      <div className="shell-body">
        {explorer !== 'hidden' && (
          <Dock
            panel="explorer"
            title="Explorer"
            shown={explorer}
            mode={mode}
            dispatch={dispatch}
            onClose={closeOverlay}
          >
            <ErrorBoundary region="The explorer" resetKey={project?.name ?? null}>
              {project ? (
                <Explorer
                  project={project}
                  selection={selection}
                  collapsed={state.collapsed}
                  onSelect={select}
                  onOpen={open}
                  onExpand={expand}
                />
              ) : (
                <p className="empty-note">No project is open.</p>
              )}
            </ErrorBoundary>
          </Dock>
        )}
        {editorVisible(state, mode) &&
          (project ? (
            <main className="shell-editor shell-editor--tabs" id="editor">
              <ErrorBoundary region="The editor" resetKey={state.view.active}>
                <EditorArea project={project} view={state.view} onCommand={command} onCloseProject={closeProject} />
              </ErrorBoundary>
            </main>
          ) : (
            <main className="shell-editor" id="editor" data-region="editor">
              <h1 className="editor-title">{workspace.title}</h1>
              <p className="editor-landing">{workspace.landing}</p>
              <p>
                No project is open. Opening and saving real projects come with the content repository (VA.2) and
                project safety (VA.5); until then nothing here reads or writes your files.
              </p>
              {features.sampleProject && (
                <div className="sample-offer">
                  <button type="button" onClick={() => act({ type: 'openProject', project: SAMPLE_PROJECT })}>
                    Open the sample project
                  </button>
                  <p className="empty-note">
                    A fixture built into the Studio, for trying tabs, selection and navigation: two packs and nine
                    definitions, titles only. It is labelled as a fixture throughout, and nothing in it is saved.
                  </p>
                </div>
              )}
            </main>
          ))}
        {inspector !== 'hidden' && (
          <Dock
            panel="inspector"
            title="Inspector"
            shown={inspector}
            mode={mode}
            dispatch={dispatch}
            onClose={closeOverlay}
          >
            <ErrorBoundary region="The inspector" resetKey={selection}>
              {project ? (
                <Inspector project={project} selection={selection} onOpen={open} />
              ) : (
                <p className="empty-note">Nothing selected.</p>
              )}
            </ErrorBoundary>
          </Dock>
        )}
      </div>

      <section className="shell-problems" aria-label="Problems" data-region="problems">
        <h2 className="problems-heading">
          <button
            type="button"
            className="problems-toggle"
            aria-expanded={state.problemsOpen}
            aria-controls="problems-body"
            onClick={() => dispatch({ type: 'toggleProblems' })}
          >
            <span className="problems-chevron" aria-hidden="true">
              {state.problemsOpen ? '▾' : '▸'}
            </span>
            Problems
          </button>
        </h2>
        {state.problemsOpen && (
          <div className="problems-body" id="problems-body">
            <p className="empty-note">No problems reported: nothing has been validated yet.</p>
          </div>
        )}
      </section>

      <footer className="shell-status">
        <span>
          {project ? (project.source === 'fixture' ? `${project.name} (fixture)` : project.name) : 'No project'}
        </span>
        <span>Local only</span>
        <span>Native validation: not run</span>
        {project && selection !== null && <span>Selected: {titleOf(project, selection)}</span>}
        {/* what a shortcut did, read out politely; the trailing no-break space alternates so a repeat is read again */}
        <span className="shell-announcement" role="status">
          {announcement.text}
          {announcement.count % 2 === 1 ? '\u00a0' : ''}
        </span>
      </footer>
    </div>
  )
}

function surfaceName(surface: Surface): string {
  return surface === 'explorer' ? 'Explorer' : surface === 'editor' ? 'Editor' : 'Inspector'
}

interface PanelToggleProps {
  readonly panel: SidePanel
  readonly label: string
  readonly shown: Placement
  readonly onToggle: (panel: SidePanel) => void
}

/** Shows or hides a side panel in the wide and intermediate layouts. Focus comes back here when its overlay closes. */
function PanelToggle({ panel, label, shown, onToggle }: PanelToggleProps) {
  return (
    <button
      type="button"
      id={toggleId(panel)}
      className="panel-toggle"
      aria-pressed={shown !== 'hidden'}
      aria-controls={panel}
      onClick={() => onToggle(panel)}
    >
      {label}
    </button>
  )
}

interface DockProps {
  readonly panel: SidePanel
  readonly title: string
  readonly shown: Placement
  readonly mode: LayoutMode
  readonly dispatch: (action: ShellAction) => void
  /** Closes the panel when it is open over the editor (Escape or Close), returning focus to its toggle. */
  readonly onClose: (panel: SidePanel) => void
  readonly children: ReactNode
}

/**
 * A side panel: docked beside the editor, or open over it (Escape closes it; Pin docks it). It is a region for F6, and
 * can take focus itself when it holds nothing focusable.
 */
function Dock({ panel, title, shown, mode, dispatch, onClose, children }: DockProps) {
  const overlay = shown === 'overlay'
  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (overlay && event.key === 'Escape') {
      event.preventDefault()
      event.stopPropagation()
      onClose(panel)
    }
  }
  return (
    <aside
      id={panel}
      className={`dock dock--${panel} dock--${shown}`}
      aria-label={title}
      data-region={panel}
      tabIndex={-1}
      onKeyDown={onKeyDown}
    >
      <div className="dock-header">
        <h2 className="dock-title">{title}</h2>
        {mode === 'intermediate' && (
          <span className="dock-actions">
            <button
              type="button"
              className="dock-action"
              aria-label={overlay ? `Pin ${title.toLowerCase()}` : `Unpin ${title.toLowerCase()}`}
              onClick={() => dispatch({ type: 'pin', panel: overlay ? panel : null })}
            >
              {overlay ? 'Pin' : 'Unpin'}
            </button>
            {overlay && (
              <button
                type="button"
                className="dock-action"
                aria-label={`Close ${title.toLowerCase()}`}
                onClick={() => onClose(panel)}
              >
                Close
              </button>
            )}
          </span>
        )}
      </div>
      <div className="dock-body">{children}</div>
    </aside>
  )
}
