import type { StudioProject } from '../project/model'
import type { SubjectKey } from '../project/subjects'
import { subjectFacts, subjectOf, subjectTitle } from '../project/subjects'
import { Facts } from './Facts'

export interface InspectorProps {
  readonly project: StudioProject
  readonly selection: SubjectKey | null
  readonly onOpen: (key: SubjectKey) => void
}

/** The inspector (UX §6): the selected subject's identity first, then its primary action, Open. */
export function Inspector({ project, selection, onOpen }: InspectorProps) {
  const subject = selection === null ? null : subjectOf(project, selection)
  if (!subject) return <p className="empty-note">Nothing selected.</p>
  const title = subjectTitle(subject)
  return (
    <div className="inspector">
      <h3 className="inspector-title">{title}</h3>
      <Facts facts={subjectFacts(subject)} />
      <button type="button" className="inspector-open" aria-label={`Open ${title}`} onClick={() => onOpen(subject.key)}>
        Open
      </button>
    </div>
  )
}
