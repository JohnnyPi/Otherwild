/**
 * Subjects: the things in a project that can be selected, opened in a tab and inspected (the project itself, a pack
 * or a definition), each named by a stable key built from its identity. A key never uses a title, so renaming a
 * subject keeps its tabs and history, and every tab shows the new title (UX §2.2).
 */

import type { DefinitionSummary, PackSummary, StudioProject } from './model'
import { definitionCount, kindLabel, presentationLabel, statusLabel } from './model'

export type SubjectKey = 'project' | `pack:${string}` | `def:${string}`

export const PROJECT_KEY: SubjectKey = 'project'

export function packKey(packId: string): SubjectKey {
  return `pack:${packId}`
}

export function definitionKey(qualifiedId: string): SubjectKey {
  return `def:${qualifiedId}`
}

export type Subject =
  | { readonly type: 'project'; readonly key: SubjectKey; readonly project: StudioProject }
  | { readonly type: 'pack'; readonly key: SubjectKey; readonly pack: PackSummary }
  | {
      readonly type: 'definition'
      readonly key: SubjectKey
      readonly definition: DefinitionSummary
      readonly pack: PackSummary
    }

/** The subject a key names in this project, or null when the project has no such subject. */
export function subjectOf(project: StudioProject, key: SubjectKey): Subject | null {
  if (key === PROJECT_KEY) return { type: 'project', key, project }
  if (key.startsWith('pack:')) {
    const id = key.slice('pack:'.length)
    const pack = project.packs.find((p) => p.id === id)
    return pack ? { type: 'pack', key, pack } : null
  }
  if (key.startsWith('def:')) {
    const id = key.slice('def:'.length)
    for (const pack of project.packs) {
      const definition = pack.definitions.find((d) => d.id === id)
      if (definition) return { type: 'definition', key, definition, pack }
    }
  }
  return null
}

export function subjectTitle(subject: Subject): string {
  switch (subject.type) {
    case 'project':
      return subject.project.name
    case 'pack':
      return subject.pack.name
    case 'definition':
      return subject.definition.title
  }
}

/** A key's title in this project, or the key itself when the project no longer has the subject. */
export function titleOf(project: StudioProject, key: SubjectKey): string {
  const subject = subjectOf(project, key)
  return subject ? subjectTitle(subject) : key
}

/** The way down to a subject, for breadcrumbs: the project, then its pack, then the definition. */
export function trail(project: StudioProject, key: SubjectKey): readonly SubjectKey[] {
  const subject = subjectOf(project, key)
  if (!subject) return []
  switch (subject.type) {
    case 'project':
      return [PROJECT_KEY]
    case 'pack':
      return [PROJECT_KEY, key]
    case 'definition':
      return [PROJECT_KEY, packKey(subject.pack.id), key]
  }
}

/** Every subject in the project, in explorer order. */
export function allSubjects(project: StudioProject): readonly SubjectKey[] {
  const keys: SubjectKey[] = [PROJECT_KEY]
  for (const pack of project.packs) {
    keys.push(packKey(pack.id))
    for (const definition of pack.definitions) keys.push(definitionKey(definition.id))
  }
  return keys
}

/** One line of a subject's identity, as the inspector and the editor show it. */
export interface Fact {
  readonly label: string
  readonly value: string
  /** Shown in monospace: an identifier. */
  readonly code?: boolean
}

export function packAccess(pack: PackSummary): string {
  return pack.readOnly ? 'Read-only dependency' : 'Project pack'
}

/** What the Studio can say about a subject: its identity and shape, never its text. */
export function subjectFacts(subject: Subject): readonly Fact[] {
  switch (subject.type) {
    case 'project': {
      const project = subject.project
      return [
        { label: 'Type', value: 'Project' },
        { label: 'Source', value: 'Fixture, built into the Studio (not read from your files)' },
        { label: 'Packs', value: String(project.packs.length) },
        { label: 'Definitions', value: String(definitionCount(project)) },
      ]
    }
    case 'pack': {
      const pack = subject.pack
      return [
        { label: 'Type', value: 'Pack' },
        { label: 'Pack ID', value: pack.id, code: true },
        { label: 'Version', value: pack.version },
        pack.dependencies.length > 0
          ? { label: 'Depends on', value: pack.dependencies.join(', '), code: true }
          : { label: 'Depends on', value: 'Nothing' },
        { label: 'Access', value: packAccess(pack) },
        { label: 'Definitions', value: String(pack.definitions.length) },
      ]
    }
    case 'definition': {
      const { definition, pack } = subject
      const facts: Fact[] = [
        { label: 'Type', value: kindLabel(definition) },
        { label: 'ID', value: definition.id, code: true },
        { label: 'Pack', value: pack.id, code: true },
        { label: 'Access', value: packAccess(pack) },
      ]
      const narrative = definition.narrative
      if (narrative) {
        facts.push({ label: 'Authoring status', value: statusLabel(narrative.status) })
        if (narrative.presentation) {
          facts.push({ label: 'Presentation', value: presentationLabel(narrative.presentation) })
        }
      }
      return facts
    }
  }
}
