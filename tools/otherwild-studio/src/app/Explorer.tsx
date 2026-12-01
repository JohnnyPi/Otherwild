import type { StudioProject } from '../project/model'
import { kindLabel, statusLabel } from '../project/model'
import type { SubjectKey } from '../project/subjects'
import { definitionKey, packAccess, packKey, PROJECT_KEY } from '../project/subjects'
import { domId } from './domIds'
import { SubjectButton } from './SubjectButton'

export interface ExplorerProps {
  readonly project: StudioProject
  readonly selection: SubjectKey | null
  readonly onSelect: (key: SubjectKey) => void
  readonly onOpen: (key: SubjectKey) => void
}

/**
 * The explorer's view of a project: the project, its packs and each pack's definitions. The sample project says
 * it's a fixture before anything else. Arrow-key tree navigation comes with the keyboard work (VA.1-D); until then
 * each entry is a button in the tab order.
 */
export function Explorer({ project, selection, onSelect, onOpen }: ExplorerProps) {
  const item = { onSelect, onOpen }
  return (
    <div className="explorer">
      {project.source === 'fixture' && (
        <p className="fixture-note">
          <span className="fixture-badge">Fixture</span> Built into the Studio. Nothing here is read from or saved to
          your files.
        </p>
      )}
      <ul className="tree" aria-label="Project contents">
        <li>
          <SubjectButton subject={PROJECT_KEY} selected={selection === PROJECT_KEY} {...item}>
            {project.name}
          </SubjectButton>
          <ul className="tree-group">
            {project.packs.map((pack) => {
              const key = packKey(pack.id)
              const meta = domId('explorer-meta', key)
              return (
                <li key={pack.id}>
                  <span className="tree-row">
                    <SubjectButton subject={key} selected={selection === key} describedBy={meta} {...item}>
                      {pack.name}
                    </SubjectButton>
                    <span className="tree-meta" id={meta}>
                      {packAccess(pack)}
                    </span>
                  </span>
                  <ul className="tree-group">
                    {pack.definitions.map((definition) => {
                      const defKey = definitionKey(definition.id)
                      const defMeta = domId('explorer-meta', defKey)
                      const status = definition.narrative ? ` · ${statusLabel(definition.narrative.status)}` : ''
                      return (
                        <li key={definition.id}>
                          <span className="tree-row">
                            <SubjectButton
                              subject={defKey}
                              selected={selection === defKey}
                              describedBy={defMeta}
                              {...item}
                            >
                              {definition.title}
                            </SubjectButton>
                            <span className="tree-meta" id={defMeta}>
                              {kindLabel(definition)}
                              {status}
                            </span>
                          </span>
                        </li>
                      )
                    })}
                  </ul>
                </li>
              )
            })}
          </ul>
        </li>
      </ul>
    </div>
  )
}
