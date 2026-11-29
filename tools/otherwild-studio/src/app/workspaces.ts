/**
 * The Studio's workspaces (UX §2.1). Only a workspace that works is offered as a choice; the rest are listed,
 * plainly labelled with the phase that brings them, and can't be clicked (no inert controls).
 */

export type WorkspaceId =
  | 'project'
  | 'fiction'
  | 'narrative'
  | 'characters'
  | 'knowledge'
  | 'dialogue'
  | 'history'
  | 'world'
  | 'missions'
  | 'logic'
  | 'build'

export interface Workspace {
  readonly id: WorkspaceId
  readonly title: string
  /** What the workspace opens on (UX §2.1). */
  readonly landing: string
  /** Whether it can be opened now. */
  readonly available: boolean
  /** The implementation-plan phase that brings it, or null if none is scheduled yet. */
  readonly plannedFor: string | null
}

export const WORKSPACES: readonly Workspace[] = [
  { id: 'project', title: 'Project', landing: 'Packs and project overview', available: true, plannedFor: null },
  { id: 'fiction', title: 'Fiction', landing: 'Searchable content library', available: false, plannedFor: 'VA.7' },
  { id: 'narrative', title: 'Narrative', landing: 'Narrative Kit explorer', available: false, plannedFor: 'VA.6' },
  { id: 'characters', title: 'Characters', landing: 'Dossier library', available: false, plannedFor: null },
  { id: 'knowledge', title: 'Knowledge', landing: 'Investigation explorer', available: false, plannedFor: 'VA.8' },
  { id: 'dialogue', title: 'Dialogue', landing: 'Topic library', available: false, plannedFor: 'VA.9' },
  { id: 'history', title: 'History', landing: 'Profiles and event library', available: false, plannedFor: 'VA.10' },
  { id: 'world', title: 'World', landing: 'Facility and ruin explorer', available: false, plannedFor: 'VA.11' },
  { id: 'missions', title: 'Missions', landing: 'Situation library', available: false, plannedFor: 'VA.12' },
  { id: 'logic', title: 'Logic', landing: 'Supported behavior library', available: false, plannedFor: 'VA.14' },
  { id: 'build', title: 'Build & Test', landing: 'Validation and build summary', available: false, plannedFor: 'VA.13' },
]

/** The workspace with this ID. */
export function workspaceById(id: WorkspaceId): Workspace {
  const found = WORKSPACES.find((w) => w.id === id)
  if (!found) throw new Error(`No workspace '${id}'.`)
  return found
}

/** What a planned workspace says about itself. */
export function plannedLabel(workspace: Workspace): string {
  return workspace.plannedFor ? `Planned for ${workspace.plannedFor}` : 'Planned, not yet scheduled'
}
