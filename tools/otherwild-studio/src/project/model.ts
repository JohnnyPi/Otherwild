/**
 * What the Studio knows of a project before the content repository (VA.2), as plain data (no React): its packs and
 * their definitions, by identity and display title only. The native `Otherwild.Content` library stays the
 * authority for what these mean; nothing here parses or validates a pack.
 */

/** The six content kinds the native loader accepts (`ContentKinds.cs`). The Studio invents no others. */
export type NativeKind = 'item' | 'recipe' | 'station' | 'resource_source' | 'device' | 'narrative'

export const NATIVE_KINDS: readonly NativeKind[] = ['item', 'recipe', 'station', 'resource_source', 'device', 'narrative']

/** A narrative's `presentation` (`DefinitionReader.Presentations`). */
export type Presentation =
  | 'note'
  | 'journal'
  | 'terminal'
  | 'system_message'
  | 'email'
  | 'audio_log'
  | 'radio'
  | 'inscription'
  | 'sign'

/** The narrative fields the Studio shows in VA.1: the shape only, never the text. */
export interface NarrativeSummary {
  readonly form: 'document' | 'dialogue'
  /** Documents only. */
  readonly presentation?: Presentation
  readonly status: 'draft' | 'ready'
}

export interface DefinitionSummary {
  /** The qualified ID (`namespace:local`), case-sensitive. This, not the title, is the definition's identity. */
  readonly id: string
  readonly kind: NativeKind
  /** The display title: a narrative's `title`, another kind's `name`. */
  readonly title: string
  /** Narratives only. */
  readonly narrative?: NarrativeSummary
}

export interface PackSummary {
  /** The pack ID, which is also the namespace of every definition in it. */
  readonly id: string
  readonly name: string
  readonly version: string
  /** The IDs of the packs this one depends on. */
  readonly dependencies: readonly string[]
  /** A read-only dependency can be inspected but not edited (UX §2.2). */
  readonly readOnly: boolean
  readonly definitions: readonly DefinitionSummary[]
}

export interface StudioProject {
  readonly name: string
  /** Where the project came from. Before VA.2 the only project is the built-in sample, a fixture. */
  readonly source: 'fixture'
  readonly packs: readonly PackSummary[]
}

const KIND_LABELS: Readonly<Record<NativeKind, string>> = {
  item: 'Item',
  recipe: 'Recipe',
  station: 'Station',
  resource_source: 'Resource source',
  device: 'Device',
  narrative: 'Narrative',
}

const PRESENTATION_LABELS: Readonly<Record<Presentation, string>> = {
  note: 'Note',
  journal: 'Journal',
  terminal: 'Terminal',
  system_message: 'System message',
  email: 'Email',
  audio_log: 'Audio log',
  radio: 'Radio',
  inscription: 'Inscription',
  sign: 'Sign',
}

/** What a definition is, in words: "Item", or "Narrative document" for a narrative. */
export function kindLabel(definition: DefinitionSummary): string {
  const kind = KIND_LABELS[definition.kind]
  return definition.narrative ? `${kind} ${definition.narrative.form}` : kind
}

export function presentationLabel(presentation: Presentation): string {
  return PRESENTATION_LABELS[presentation]
}

export function statusLabel(status: NarrativeSummary['status']): string {
  return status === 'draft' ? 'Draft' : 'Ready'
}

/** How many definitions the project holds, over all its packs. */
export function definitionCount(project: StudioProject): number {
  return project.packs.reduce((sum, pack) => sum + pack.definitions.length, 0)
}
