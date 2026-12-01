import type { PackSummary, StudioProject } from '../project/model'
import { kindLabel, statusLabel } from '../project/model'
import type { Subject, SubjectKey } from '../project/subjects'
import { definitionKey, packAccess, packKey, subjectFacts, subjectTitle, titleOf, trail } from '../project/subjects'
import { Facts } from './Facts'
import { SubjectButton } from './SubjectButton'

export interface SubjectEditorProps {
  readonly project: StudioProject
  readonly subject: Subject
  readonly selection: SubjectKey | null
  readonly onSelect: (key: SubjectKey) => void
  readonly onOpen: (key: SubjectKey) => void
  readonly onCloseProject: () => void
}

/**
 * A tab's editor. In VA.1 every editor is read-only and shows identity and shape: the project's packs, a pack's
 * definitions, a definition's facts. Writing, source and graph views arrive with their phases (VA.2 onward).
 */
export function SubjectEditor({ project, subject, selection, onSelect, onOpen, onCloseProject }: SubjectEditorProps) {
  const list = { selection, onSelect, onOpen }
  return (
    <article className="subject-editor">
      <Breadcrumbs project={project} subject={subject.key} onOpen={onOpen} />
      <h1 className="editor-title">{subjectTitle(subject)}</h1>
      {subject.type === 'project' && (
        <>
          {project.source === 'fixture' && (
            <p className="fixture-banner">
              <span className="fixture-badge">Fixture</span> This sample project is built into the Studio for trying
              tabs, selection and navigation. It isn&apos;t read from your files, nothing in it is saved, and its
              definitions hold titles only.
            </p>
          )}
          <Facts facts={subjectFacts(subject)} />
          <h2 className="editor-section">Packs</h2>
          <PackTable packs={project.packs} {...list} />
          <p>
            <button type="button" onClick={onCloseProject}>
              Close the sample project
            </button>
          </p>
        </>
      )}
      {subject.type === 'pack' && (
        <>
          <Facts facts={subjectFacts(subject)} />
          <h2 className="editor-section">Definitions</h2>
          <DefinitionTable pack={subject.pack} {...list} />
        </>
      )}
      {subject.type === 'definition' && (
        <>
          <Facts facts={subjectFacts(subject)} />
          <h2 className="editor-section">Content</h2>
          <p className="empty-note">
            {project.source === 'fixture'
              ? 'The sample project holds identities and titles only: no prose, no dialogue lines and no source files.'
              : 'Nothing to show yet.'}{' '}
            Writing and source views arrive with the content repository (VA.2) and the Fiction workspace (VA.7).
          </p>
          {subject.pack.readOnly && (
            <p className="empty-note">This definition is in a read-only dependency: it can be inspected, not edited.</p>
          )}
        </>
      )}
    </article>
  )
}

interface BreadcrumbsProps {
  readonly project: StudioProject
  readonly subject: SubjectKey
  readonly onOpen: (key: SubjectKey) => void
}

/** Where the subject sits (UX §2.2): each step above it opens that step's tab. */
function Breadcrumbs({ project, subject, onOpen }: BreadcrumbsProps) {
  const steps = trail(project, subject)
  if (steps.length < 2) return null
  return (
    <nav className="breadcrumbs" aria-label="Breadcrumb">
      <ol>
        {steps.map((key) => (
          <li key={key}>
            {key === subject ? (
              <span aria-current="location">{titleOf(project, key)}</span>
            ) : (
              <button type="button" className="breadcrumb-button" onClick={() => onOpen(key)}>
                {titleOf(project, key)}
              </button>
            )}
          </li>
        ))}
      </ol>
    </nav>
  )
}

interface ListProps {
  readonly selection: SubjectKey | null
  readonly onSelect: (key: SubjectKey) => void
  readonly onOpen: (key: SubjectKey) => void
}

function PackTable({ packs, selection, onSelect, onOpen }: ListProps & { readonly packs: readonly PackSummary[] }) {
  return (
    <table className="subject-table">
      <thead>
        <tr>
          <th scope="col">Pack</th>
          <th scope="col">ID</th>
          <th scope="col">Version</th>
          <th scope="col">Access</th>
          <th scope="col">Definitions</th>
        </tr>
      </thead>
      <tbody>
        {packs.map((pack) => {
          const key = packKey(pack.id)
          return (
            <tr key={pack.id}>
              <th scope="row">
                <SubjectButton subject={key} selected={selection === key} onSelect={onSelect} onOpen={onOpen}>
                  {pack.name}
                </SubjectButton>
              </th>
              <td>
                <code>{pack.id}</code>
              </td>
              <td>{pack.version}</td>
              <td>{packAccess(pack)}</td>
              <td>{pack.definitions.length}</td>
            </tr>
          )
        })}
      </tbody>
    </table>
  )
}

function DefinitionTable({ pack, selection, onSelect, onOpen }: ListProps & { readonly pack: PackSummary }) {
  return (
    <table className="subject-table">
      <thead>
        <tr>
          <th scope="col">Title</th>
          <th scope="col">Kind</th>
          <th scope="col">ID</th>
          <th scope="col">Status</th>
        </tr>
      </thead>
      <tbody>
        {pack.definitions.map((definition) => {
          const key = definitionKey(definition.id)
          return (
            <tr key={definition.id}>
              <th scope="row">
                <SubjectButton subject={key} selected={selection === key} onSelect={onSelect} onOpen={onOpen}>
                  {definition.title}
                </SubjectButton>
              </th>
              <td>{kindLabel(definition)}</td>
              <td>
                <code>{definition.id}</code>
              </td>
              <td>{definition.narrative ? statusLabel(definition.narrative.status) : '—'}</td>
            </tr>
          )
        })}
      </tbody>
    </table>
  )
}
