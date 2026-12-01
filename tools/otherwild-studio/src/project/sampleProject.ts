/**
 * The sample project (fixture mode, VA.1-C): a small synthetic project built into the Studio, so its tabs,
 * navigation and inspector can be tried before real projects arrive (VA.2). It is labelled as a fixture wherever it
 * shows, is never read from or written to disk, and holds identities and titles only: no prose, no dialogue lines,
 * no canon. Its packs use the `fixture.` namespace, so nothing in it can be mistaken for the game's own content.
 */

import type { DefinitionSummary, Presentation, StudioProject } from './model'

function narrativeDocument(
  local: string,
  title: string,
  presentation: Presentation,
  status: 'draft' | 'ready',
): DefinitionSummary {
  return {
    id: `fixture.sample:${local}`,
    kind: 'narrative',
    title,
    narrative: { form: 'document', presentation, status },
  }
}

export const SAMPLE_PROJECT: StudioProject = {
  name: 'Sample project',
  source: 'fixture',
  packs: [
    {
      id: 'fixture.sample',
      name: 'Sample pack',
      version: '0.1.0',
      dependencies: ['fixture.reference'],
      readOnly: false,
      definitions: [
        narrativeDocument('NAR-DOC-0001', 'Sample note', 'note', 'draft'),
        narrativeDocument('NAR-DOC-0002', 'Sample journal entry', 'journal', 'draft'),
        narrativeDocument('NAR-DOC-0003', 'Sample terminal log', 'terminal', 'ready'),
        narrativeDocument('NAR-DOC-0004', 'Sample email', 'email', 'draft'),
        narrativeDocument('NAR-DOC-0005', 'Sample audio log', 'audio_log', 'draft'),
        {
          id: 'fixture.sample:NAR-DLG-0001',
          kind: 'narrative',
          title: 'Sample conversation',
          narrative: { form: 'dialogue', status: 'draft' },
        },
      ],
    },
    {
      id: 'fixture.reference',
      name: 'Reference pack',
      version: '1.0.0',
      dependencies: [],
      readOnly: true,
      definitions: [
        { id: 'fixture.reference:flashlight', kind: 'item', title: 'Flashlight' },
        { id: 'fixture.reference:battery', kind: 'item', title: 'Battery' },
        { id: 'fixture.reference:generator', kind: 'device', title: 'Generator' },
      ],
    },
  ],
}
