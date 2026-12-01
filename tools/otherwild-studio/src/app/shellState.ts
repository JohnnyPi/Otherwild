/**
 * The shell's state, as a pure reducer (no React): which workspace and project are open, the editor's tabs and
 * history (`navigation.ts`), and where the explorer and the inspector are in each of the three layouts. Each layout
 * keeps its own arrangement, so a window resized across a breakpoint and back finds its panels as it left them, and
 * a reflow never touches the tabs or the selection (UX §3.2). The explorer's collapsed rows live here too, so they
 * survive the explorer being hidden (VA.1-D).
 */

import type { StudioProject } from '../project/model'
import type { SubjectKey } from '../project/subjects'
import { PROJECT_KEY } from '../project/subjects'
import type { LayoutMode } from './layout'
import type { EditorView, NavAction } from './navigation'
import { emptyView, navigate } from './navigation'
import type { WorkspaceId } from './workspaces'
import { workspaceById } from './workspaces'

/** The two side panels. */
export type SidePanel = 'explorer' | 'inspector'

/** What a compact layout shows: one surface at a time. */
export type Surface = 'explorer' | 'editor' | 'inspector'

/** Where a side panel is: docked beside the editor, open over it, or not shown. */
export type Placement = 'docked' | 'overlay' | 'hidden'

export interface ShellState {
  readonly workspace: WorkspaceId
  /** Wide: which side panels are docked open. */
  readonly wide: { readonly explorer: boolean; readonly inspector: boolean }
  /** Intermediate: the one side panel pinned beside the editor, if any. */
  readonly pinned: SidePanel | null
  /** Intermediate: the side panel open over the editor, if any (one at a time). */
  readonly overlay: SidePanel | null
  /** Compact: the surface shown. */
  readonly surface: Surface
  /** Whether the problems panel is expanded. */
  readonly problemsOpen: boolean
  /** The open project, or null. Before VA.2 the only project there is is the sample (a fixture). */
  readonly project: StudioProject | null
  /** The editor's tabs, selection and history for the open project. */
  readonly view: EditorView
  /** The explorer rows the user collapsed, for the open project (everything starts expanded). */
  readonly collapsed: readonly SubjectKey[]
}

export const initialShell: ShellState = {
  workspace: 'project',
  wide: { explorer: true, inspector: true },
  pinned: null,
  overlay: null,
  surface: 'editor',
  problemsOpen: true,
  project: null,
  view: emptyView,
  collapsed: [],
}

export type ShellAction =
  | { readonly type: 'togglePanel'; readonly panel: SidePanel; readonly mode: LayoutMode }
  | { readonly type: 'pin'; readonly panel: SidePanel | null }
  | { readonly type: 'closeOverlay' }
  | { readonly type: 'showSurface'; readonly surface: Surface }
  | { readonly type: 'toggleProblems' }
  | { readonly type: 'selectWorkspace'; readonly workspace: WorkspaceId }
  | { readonly type: 'openProject'; readonly project: StudioProject }
  | { readonly type: 'closeProject' }
  | { readonly type: 'navigate'; readonly action: NavAction }
  | { readonly type: 'setExpanded'; readonly key: SubjectKey; readonly expanded: boolean }

export function shellReducer(state: ShellState, action: ShellAction): ShellState {
  switch (action.type) {
    case 'togglePanel':
      return togglePanel(state, action.panel, action.mode)
    case 'pin':
      if (action.panel === null) return { ...state, pinned: null }
      return { ...state, pinned: action.panel, overlay: state.overlay === action.panel ? null : state.overlay }
    case 'closeOverlay':
      return state.overlay === null ? state : { ...state, overlay: null }
    case 'showSurface':
      return { ...state, surface: action.surface }
    case 'toggleProblems':
      return { ...state, problemsOpen: !state.problemsOpen }
    case 'selectWorkspace':
      // a planned workspace can't be opened; opening one in a compact layout shows the editor
      if (!workspaceById(action.workspace).available) return state
      return { ...state, workspace: action.workspace, surface: 'editor' }
    case 'openProject':
      // a project opens on its overview, with nothing behind it in the history
      return showEditor({
        ...state,
        project: action.project,
        view: navigate(emptyView, { type: 'open', key: PROJECT_KEY }, action.project),
        collapsed: [],
      })
    case 'closeProject':
      return state.project === null ? state : { ...state, project: null, view: emptyView, collapsed: [] }
    case 'setExpanded': {
      if (state.project === null) return state
      const shut = state.collapsed.includes(action.key)
      if (shut !== action.expanded) return state
      return {
        ...state,
        collapsed: action.expanded ? state.collapsed.filter((k) => k !== action.key) : [...state.collapsed, action.key],
      }
    }
    case 'navigate': {
      if (state.project === null) return state
      const view = navigate(state.view, action.action, state.project)
      if (view === state.view) return state
      const moved = action.action.type === 'open' || action.action.type === 'back' || action.action.type === 'forward'
      return moved ? showEditor({ ...state, view }) : { ...state, view }
    }
  }
}

/** Brings the editor into view after something opens: a compact layout shows it, and a panel open over it closes. */
function showEditor(state: ShellState): ShellState {
  return { ...state, surface: 'editor', overlay: null }
}

function togglePanel(state: ShellState, panel: SidePanel, mode: LayoutMode): ShellState {
  switch (mode) {
    case 'wide':
      return { ...state, wide: { ...state.wide, [panel]: !state.wide[panel] } }
    case 'intermediate':
      // a pinned panel toggled off is unpinned and hidden; otherwise it opens over the editor, closing any other
      if (state.pinned === panel) return { ...state, pinned: null }
      return { ...state, overlay: state.overlay === panel ? null : panel }
    case 'compact':
      return { ...state, surface: state.surface === panel ? 'editor' : panel }
  }
}

/** Where a side panel goes in a layout. */
export function placement(state: ShellState, mode: LayoutMode, panel: SidePanel): Placement {
  switch (mode) {
    case 'wide':
      return state.wide[panel] ? 'docked' : 'hidden'
    case 'intermediate':
      if (state.pinned === panel) return 'docked'
      return state.overlay === panel ? 'overlay' : 'hidden'
    case 'compact':
      return state.surface === panel ? 'docked' : 'hidden'
  }
}

/** Whether the editor (the central workspace) is shown: always, except behind another compact surface. */
export function editorVisible(state: ShellState, mode: LayoutMode): boolean {
  return mode !== 'compact' || state.surface === 'editor'
}
