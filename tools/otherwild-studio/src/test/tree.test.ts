import { describe, expect, it } from 'vitest'
import { tabStop, treeMove, treeRows } from '../app/tree'
import { SAMPLE_PROJECT } from '../project/sampleProject'
import { definitionKey, packKey, PROJECT_KEY } from '../project/subjects'

const SAMPLE = packKey('fixture.sample')
const REFERENCE = packKey('fixture.reference')
const NOTE = definitionKey('fixture.sample:NAR-DOC-0001')
const CONVERSATION = definitionKey('fixture.sample:NAR-DLG-0001')
const FLASHLIGHT = definitionKey('fixture.reference:flashlight')
const GENERATOR = definitionKey('fixture.reference:generator')

describe('the explorer tree', () => {
  it('lists the project, its packs and their definitions, with levels and places among siblings', () => {
    const rows = treeRows(SAMPLE_PROJECT, [])
    expect(rows).toHaveLength(12)
    expect(rows[0]).toMatchObject({ key: PROJECT_KEY, level: 1, hasChildren: true, expanded: true, setSize: 1 })
    expect(rows[1]).toMatchObject({ key: SAMPLE, level: 2, parent: PROJECT_KEY, position: 1, setSize: 2 })
    expect(rows[2]).toMatchObject({ key: NOTE, level: 3, parent: SAMPLE, position: 1, setSize: 6, hasChildren: false })
    expect(rows[8]).toMatchObject({ key: REFERENCE, position: 2, setSize: 2 })
    expect(rows[11]).toMatchObject({ key: GENERATOR, position: 3, setSize: 3 })
  })

  it('leaves out the children of collapsed rows', () => {
    const rows = treeRows(SAMPLE_PROJECT, [SAMPLE])
    expect(rows.map((r) => r.key)).toEqual([PROJECT_KEY, SAMPLE, REFERENCE, FLASHLIGHT, rows[4].key, GENERATOR])
    expect(rows[1].expanded).toBe(false)
    expect(treeRows(SAMPLE_PROJECT, [PROJECT_KEY])).toHaveLength(1)
  })

  it('moves with Up, Down, Home and End, and stays put at the ends', () => {
    const rows = treeRows(SAMPLE_PROJECT, [])
    expect(treeMove(rows, PROJECT_KEY, 'ArrowDown')).toEqual({ type: 'focus', key: SAMPLE })
    expect(treeMove(rows, SAMPLE, 'ArrowUp')).toEqual({ type: 'focus', key: PROJECT_KEY })
    expect(treeMove(rows, PROJECT_KEY, 'ArrowUp')).toBeNull()
    expect(treeMove(rows, NOTE, 'End')).toEqual({ type: 'focus', key: GENERATOR })
    expect(treeMove(rows, GENERATOR, 'ArrowDown')).toBeNull()
    expect(treeMove(rows, GENERATOR, 'Home')).toEqual({ type: 'focus', key: PROJECT_KEY })
  })

  it('expands or goes in with Right, and collapses or goes up with Left', () => {
    const open = treeRows(SAMPLE_PROJECT, [])
    expect(treeMove(open, SAMPLE, 'ArrowRight')).toEqual({ type: 'focus', key: NOTE })
    expect(treeMove(open, NOTE, 'ArrowRight')).toBeNull()
    expect(treeMove(open, NOTE, 'ArrowLeft')).toEqual({ type: 'focus', key: SAMPLE })
    expect(treeMove(open, SAMPLE, 'ArrowLeft')).toEqual({ type: 'collapse', key: SAMPLE })
    const shut = treeRows(SAMPLE_PROJECT, [SAMPLE])
    expect(treeMove(shut, SAMPLE, 'ArrowRight')).toEqual({ type: 'expand', key: SAMPLE })
    expect(treeMove(shut, SAMPLE, 'ArrowLeft')).toEqual({ type: 'focus', key: PROJECT_KEY })
    expect(treeMove(shut, PROJECT_KEY, 'ArrowLeft')).toEqual({ type: 'collapse', key: PROJECT_KEY })
  })

  it('selects with Space, opens with Enter, and ignores keys it has no use for', () => {
    const rows = treeRows(SAMPLE_PROJECT, [])
    expect(treeMove(rows, NOTE, ' ')).toEqual({ type: 'select', key: NOTE })
    expect(treeMove(rows, NOTE, 'Enter')).toEqual({ type: 'open', key: NOTE })
    expect(treeMove(rows, NOTE, 'Tab')).toBeNull()
    expect(treeMove(rows, NOTE, 'F2')).toBeNull()
  })

  it('moves to the next row starting with a typed letter, wrapping round', () => {
    const rows = treeRows(SAMPLE_PROJECT, [])
    expect(treeMove(rows, PROJECT_KEY, 'r')).toEqual({ type: 'focus', key: REFERENCE })
    expect(treeMove(rows, CONVERSATION, 'S')).toEqual({ type: 'focus', key: PROJECT_KEY })
    expect(treeMove(rows, PROJECT_KEY, 'g')).toEqual({ type: 'focus', key: GENERATOR })
    expect(treeMove(rows, PROJECT_KEY, 'z')).toBeNull()
  })

  it('keeps one row in the tab order: the focused one, else the selection or the nearest row above it', () => {
    const open = treeRows(SAMPLE_PROJECT, [])
    expect(tabStop(open, SAMPLE_PROJECT, null, null)).toBe(PROJECT_KEY)
    expect(tabStop(open, SAMPLE_PROJECT, null, NOTE)).toBe(NOTE)
    expect(tabStop(open, SAMPLE_PROJECT, REFERENCE, NOTE)).toBe(REFERENCE)
    const shut = treeRows(SAMPLE_PROJECT, [SAMPLE])
    expect(tabStop(shut, SAMPLE_PROJECT, NOTE, NOTE)).toBe(SAMPLE)
  })
})
