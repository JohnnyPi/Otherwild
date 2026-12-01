import { describe, expect, it } from 'vitest'
import { activeTab, emptyView, HISTORY_LIMIT, navigate, selectionOf, withScroll } from '../app/navigation'
import type { EditorView, NavAction } from '../app/navigation'
import type { StudioProject } from '../project/model'
import { SAMPLE_PROJECT } from '../project/sampleProject'
import { definitionKey, packKey, PROJECT_KEY, titleOf } from '../project/subjects'

const SAMPLE = packKey('fixture.sample')
const REFERENCE = packKey('fixture.reference')
const NOTE = definitionKey('fixture.sample:NAR-DOC-0001')
const EMAIL = definitionKey('fixture.sample:NAR-DOC-0004')
const BATTERY = definitionKey('fixture.reference:battery')

const run = (view: EditorView, ...actions: NavAction[]): EditorView =>
  actions.reduce((v, a) => navigate(v, a, SAMPLE_PROJECT), view)

const keys = (view: EditorView) => view.tabs.map((t) => t.key)

/** The project's overview open in a tab, as a newly opened project starts. */
const opened = run(emptyView, { type: 'open', key: PROJECT_KEY })

describe('editor tabs', () => {
  it('open a subject in a new tab after the active one, and select it', () => {
    let view = run(opened, { type: 'open', key: REFERENCE })
    expect(keys(view)).toEqual([PROJECT_KEY, REFERENCE])
    view = run(view, { type: 'activate', key: PROJECT_KEY }, { type: 'open', key: SAMPLE })
    expect(keys(view)).toEqual([PROJECT_KEY, SAMPLE, REFERENCE])
    expect(view.active).toBe(SAMPLE)
    expect(selectionOf(view)).toBe(SAMPLE)
  })

  it('focus an open tab instead of opening its subject twice', () => {
    const view = run(opened, { type: 'open', key: SAMPLE }, { type: 'open', key: NOTE }, { type: 'open', key: SAMPLE })
    expect(keys(view)).toEqual([PROJECT_KEY, SAMPLE, NOTE])
    expect(view.active).toBe(SAMPLE)
  })

  it('treat selecting as no navigation: the inspector changes, the tabs and history do not', () => {
    const before = run(opened, { type: 'open', key: SAMPLE })
    const after = run(before, { type: 'select', key: NOTE })
    expect(selectionOf(after)).toBe(NOTE)
    expect(after.tabs.length).toBe(before.tabs.length)
    expect(after.active).toBe(SAMPLE)
    expect(after.back).toBe(before.back)
    expect(after.forward).toBe(before.forward)
  })

  it('close without touching the project, making the tab to the right (else left) active', () => {
    const view = run(
      opened,
      { type: 'open', key: SAMPLE },
      { type: 'open', key: NOTE },
      { type: 'activate', key: SAMPLE },
    )
    const middle = run(view, { type: 'close', key: SAMPLE })
    expect(keys(middle)).toEqual([PROJECT_KEY, NOTE])
    expect(middle.active).toBe(NOTE)
    const last = run(middle, { type: 'close', key: NOTE })
    expect(last.active).toBe(PROJECT_KEY)
    expect(SAMPLE_PROJECT.packs[0].definitions).toHaveLength(6)

    // with the last tab closed, what was selected stays selected
    const none = run(last, { type: 'select', key: BATTERY }, { type: 'close', key: PROJECT_KEY })
    expect(none.tabs).toHaveLength(0)
    expect(none.active).toBeNull()
    expect(selectionOf(none)).toBe(BATTERY)
  })

  it('label each tab from its subject, so a renamed subject keeps its tab and shows the new title', () => {
    const view = run(opened, { type: 'open', key: NOTE })
    const renamed: StudioProject = {
      ...SAMPLE_PROJECT,
      packs: SAMPLE_PROJECT.packs.map((p) => ({
        ...p,
        definitions: p.definitions.map((d) =>
          d.id === 'fixture.sample:NAR-DOC-0001' ? { ...d, title: 'Renamed note' } : d,
        ),
      })),
    }
    expect(titleOf(SAMPLE_PROJECT, view.active!)).toBe('Sample note')
    expect(titleOf(renamed, view.active!)).toBe('Renamed note')
    expect(navigate(view, { type: 'open', key: NOTE }, renamed).tabs).toHaveLength(2)
  })
})

describe('Back and Forward', () => {
  it('put back the tab, its selection and its scroll position', () => {
    const view = run(
      opened,
      { type: 'open', key: SAMPLE },
      { type: 'select', key: EMAIL },
      { type: 'open', key: REFERENCE, scrollTop: 240 },
    )
    expect(view.active).toBe(REFERENCE)

    const back = run(view, { type: 'back', scrollTop: 30 })
    expect(back.active).toBe(SAMPLE)
    expect(selectionOf(back)).toBe(EMAIL)
    expect(activeTab(back)!.scroll).toBe(240)
    expect(back.restored).toBeGreaterThan(view.restored)

    const forward = run(back, { type: 'forward' })
    expect(forward.active).toBe(REFERENCE)
    expect(activeTab(forward)!.scroll).toBe(30)
    expect(forward.forward).toHaveLength(0)
  })

  it('reopen a closed tab when going back to it, and go back to the active tab just closed first', () => {
    const view = run(opened, { type: 'open', key: NOTE }, { type: 'open', key: SAMPLE }, { type: 'close', key: NOTE })
    expect(keys(view)).toEqual([PROJECT_KEY, SAMPLE])
    const back = run(view, { type: 'back' })
    expect(back.active).toBe(NOTE)
    expect(keys(back)).toEqual([PROJECT_KEY, SAMPLE, NOTE])

    const closed = run(
      opened,
      { type: 'open', key: NOTE },
      { type: 'select', key: BATTERY },
      { type: 'close', key: NOTE, scrollTop: 75 },
    )
    expect(closed.active).toBe(PROJECT_KEY)
    const reopened = run(closed, { type: 'back' })
    expect(reopened.active).toBe(NOTE)
    expect(selectionOf(reopened)).toBe(BATTERY)
    expect(activeTab(reopened)!.scroll).toBe(75)
    expect(reopened.back.map((p) => p.key)).toEqual([PROJECT_KEY])
  })

  it('skip places whose subject has left the project, and ignore subjects it never had', () => {
    const view = run(opened, { type: 'open', key: BATTERY }, { type: 'open', key: SAMPLE })
    const without: StudioProject = {
      ...SAMPLE_PROJECT,
      packs: SAMPLE_PROJECT.packs.map((p) => ({
        ...p,
        definitions: p.definitions.filter((d) => d.id !== 'fixture.reference:battery'),
      })),
    }
    const back = navigate(view, { type: 'back' }, without)
    expect(back.active).toBe(PROJECT_KEY)
    expect(back.back).toHaveLength(0)

    // a place on the tab already showing is skipped too
    const here: EditorView = {
      ...emptyView,
      tabs: [{ key: PROJECT_KEY, selection: PROJECT_KEY, scroll: 0 }, { key: SAMPLE, selection: SAMPLE, scroll: 0 }],
      active: SAMPLE,
      back: [{ key: PROJECT_KEY, selection: PROJECT_KEY, scroll: 0 }, { key: SAMPLE, selection: NOTE, scroll: 9 }],
    }
    expect(run(here, { type: 'back' }).active).toBe(PROJECT_KEY)
    expect(run(here, { type: 'back' }).back).toHaveLength(0)

    expect(run(opened, { type: 'open', key: definitionKey('fixture.sample:NAR-DOC-9999') })).toBe(opened)
    expect(run(opened, { type: 'select', key: packKey('fixture.missing') })).toBe(opened)
  })

  it(`keep at most ${HISTORY_LIMIT} places, and do nothing with an empty history`, () => {
    expect(run(opened, { type: 'back' })).toBe(opened)
    expect(run(opened, { type: 'forward' })).toBe(opened)
    let view = run(opened, { type: 'open', key: SAMPLE })
    for (let i = 0; i < HISTORY_LIMIT + 10; i++) {
      view = run(view, { type: 'activate', key: i % 2 === 0 ? PROJECT_KEY : SAMPLE })
    }
    expect(view.back).toHaveLength(HISTORY_LIMIT)
  })

  it("carry the editor's scroll position only on actions that leave a place", () => {
    expect(withScroll({ type: 'select', key: NOTE }, 99)).toEqual({ type: 'select', key: NOTE })
    expect(withScroll({ type: 'close', key: NOTE }, 99)).toEqual({ type: 'close', key: NOTE, scrollTop: 99 })
    expect(withScroll({ type: 'back' }, 7)).toEqual({ type: 'back', scrollTop: 7 })
  })
})
