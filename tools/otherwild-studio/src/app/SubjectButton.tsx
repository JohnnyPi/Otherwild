import type { ReactNode } from 'react'
import type { SubjectKey } from '../project/subjects'

export interface SubjectButtonProps {
  readonly subject: SubjectKey
  readonly selected: boolean
  readonly onSelect: (key: SubjectKey) => void
  readonly onOpen: (key: SubjectKey) => void
  /** The ID of the text that describes the subject (its kind, access or status), if any. */
  readonly describedBy?: string
  readonly children: ReactNode
}

/**
 * A subject in a list (the explorer or an editor's table). A click selects it, which only changes what the inspector
 * shows; a double-click opens it in a tab (UX §2.2). The inspector's Open button opens it from the keyboard.
 */
export function SubjectButton({ subject, selected, onSelect, onOpen, describedBy, children }: SubjectButtonProps) {
  return (
    <button
      type="button"
      className="subject-button"
      aria-current={selected ? 'true' : undefined}
      aria-describedby={describedBy}
      onClick={() => onSelect(subject)}
      onDoubleClick={() => onOpen(subject)}
    >
      {children}
    </button>
  )
}
