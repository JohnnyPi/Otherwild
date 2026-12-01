import { useReducer, useSyncExternalStore } from 'react'
import type { KeyboardEvent, ReactNode } from 'react'
import { SAMPLE_PROJECT } from '../project/sampleProject'
import type { SubjectKey } from '../project/subjects'
import { titleOf } from '../project/subjects'
import { editorScrollTop } from './domIds'
import { EditorArea } from './EditorArea'
import { Explorer } from './Explorer'
import { FEATURES } from './features'
import type { Features } from './features'
import { Inspector } from './Inspector'
import { layoutFor, WIDE_FROM } from './layout'
import type { LayoutMode } from './layout'
import { selectionOf, withScroll } from './navigation'
import type { NavCommand } from './navigation'
import { editorVisible, initialShell, placement, shellReducer } from './shellState'
import type { Placement, ShellAction, SidePanel, Surface } from './shellState'
import { plannedLabel, workspaceById, WORKSPACES } from './workspaces'

/**
 * The application shell (UX §3): top bar, workspace navigation, explorer, editor, inspector, problems and status
 * line, each a labelled landmark. Wide windows dock all three columns; intermediate ones open a side panel over the
 * editor (one can be pinned); compact ones show one surface at a time (VA.1-B). The editor has tabs and Back and
 * Forward, and the built-in sample project can be opened to try them, always labelled as a fixture (VA.1-C). Real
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

export function Shell({ width, features = FEATURES }: ShellProps) {
  const measured = useSyncExternalStore(subscribeToResize, windowWidth, unmeasuredWidth)
  const mode = layoutFor(width ?? measured)
  const [state, dispatch] = useReducer(shellReducer, initialShell)
  const workspace = workspaceById(state.workspace)
  const project = state.project
  const selection = selectionOf(state.view)
  const command = (c: NavCommand) => dispatch({ type: 'navigate', action: withScroll(c, editorScrollTop()) })
  const select = (key: SubjectKey) => command({ type: 'select', key })
  const open = (key: SubjectKey) => command({ type: 'open', key })
  const closeProject = () => dispatch({ type: 'closeProject' })
  const explorer = placement(state, mode, 'explorer')
  const inspector = placement(state, mode, 'inspector')
  const available = WORKSPACES.filter((w) => w.available)
  const planned = WORKSPACES.filter((w) => !w.available)

  return (
    <div className={`shell shell--${mode}`} data-layout={mode}>
      <header className="shell-topbar">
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
            <PanelToggle panel="explorer" label="Explorer" shown={explorer} mode={mode} dispatch={dispatch} />
            <PanelToggle panel="inspector" label="Inspector" shown={inspector} mode={mode} dispatch={dispatch} />
          </div>
        )}
        <span className="shell-save" role="status">
          {project?.source === 'fixture' ? 'Fixture: nothing is saved' : 'Nothing to save'}
        </span>
      </header>

      <nav className="shell-workspaces" aria-label="Workspaces">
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
          <Dock panel="explorer" title="Explorer" shown={explorer} mode={mode} dispatch={dispatch}>
            {project ? (
              <Explorer project={project} selection={selection} onSelect={select} onOpen={open} />
            ) : (
              <p className="empty-note">No project is open.</p>
            )}
          </Dock>
        )}
        {editorVisible(state, mode) &&
          (project ? (
            <main className="shell-editor shell-editor--tabs" id="editor">
              <EditorArea project={project} view={state.view} onCommand={command} onCloseProject={closeProject} />
            </main>
          ) : (
            <main className="shell-editor" id="editor">
              <h1 className="editor-title">{workspace.title}</h1>
              <p className="editor-landing">{workspace.landing}</p>
              <p>
                No project is open. Opening and saving real projects come with the content repository (VA.2) and
                project safety (VA.5); until then nothing here reads or writes your files.
              </p>
              {features.sampleProject && (
                <div className="sample-offer">
                  <button type="button" onClick={() => dispatch({ type: 'openProject', project: SAMPLE_PROJECT })}>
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
          <Dock panel="inspector" title="Inspector" shown={inspector} mode={mode} dispatch={dispatch}>
            {project ? (
              <Inspector project={project} selection={selection} onOpen={open} />
            ) : (
              <p className="empty-note">Nothing selected.</p>
            )}
          </Dock>
        )}
      </div>

      <section className="shell-problems" aria-label="Problems">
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
  readonly mode: LayoutMode
  readonly dispatch: (action: ShellAction) => void
}

/** Shows or hides a side panel in the wide and intermediate layouts. */
function PanelToggle({ panel, label, shown, mode, dispatch }: PanelToggleProps) {
  return (
    <button
      type="button"
      className="panel-toggle"
      aria-pressed={shown !== 'hidden'}
      aria-controls={panel}
      onClick={() => dispatch({ type: 'togglePanel', panel, mode })}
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
  readonly children: ReactNode
}

/** A side panel: docked beside the editor, or open over it (Escape closes it; Pin docks it). */
function Dock({ panel, title, shown, mode, dispatch, children }: DockProps) {
  const overlay = shown === 'overlay'
  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (overlay && event.key === 'Escape') {
      event.stopPropagation()
      dispatch({ type: 'closeOverlay' })
    }
  }
  return (
    <aside id={panel} className={`dock dock--${panel} dock--${shown}`} aria-label={title} onKeyDown={onKeyDown}>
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
                onClick={() => dispatch({ type: 'closeOverlay' })}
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
