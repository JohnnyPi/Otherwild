import { describe, expect, it } from 'vitest'
import { definitionCount, NATIVE_KINDS } from '../project/model'
import { SAMPLE_PROJECT } from '../project/sampleProject'
import { allSubjects, subjectOf, subjectTitle, trail } from '../project/subjects'

// The native rules (`IdRules.cs`), copied here only to check the fixture; the Studio's own ID rules arrive in VA.2.
const NAMESPACE = /^[a-z][a-z0-9-]*(\.[a-z][a-z0-9-]*)*$/
const KEBAB = /^[a-z0-9]+(-[a-z0-9]+)*$/
const CATALOG = /^[A-Z]{2,4}(-[A-Z0-9]+)+$/

describe('the sample project', () => {
  it('is labelled as a fixture, in its own namespace', () => {
    expect(SAMPLE_PROJECT.source).toBe('fixture')
    expect(SAMPLE_PROJECT.packs.map((p) => p.id)).toEqual(['fixture.sample', 'fixture.reference'])
    expect(definitionCount(SAMPLE_PROJECT)).toBe(9)
    expect(SAMPLE_PROJECT.packs.filter((p) => p.readOnly).map((p) => p.id)).toEqual(['fixture.reference'])
  })

  it('uses only IDs and kinds the native loader accepts', () => {
    for (const pack of SAMPLE_PROJECT.packs) {
      expect(pack.id.length).toBeLessThanOrEqual(40)
      expect(NAMESPACE.test(pack.id)).toBe(true)
      for (const definition of pack.definitions) {
        const [namespace, local, extra] = definition.id.split(':')
        expect(extra).toBeUndefined()
        expect(namespace).toBe(pack.id)
        expect(KEBAB.test(local) || CATALOG.test(local)).toBe(true)
        expect(definition.id.length).toBeLessThanOrEqual(64)
        expect(NATIVE_KINDS).toContain(definition.kind)
        expect(definition.narrative !== undefined).toBe(definition.kind === 'narrative')
      }
    }
  })

  it('holds identities and titles only, never prose', () => {
    const allowed = new Set(['id', 'kind', 'title', 'narrative'])
    for (const definition of SAMPLE_PROJECT.packs.flatMap((p) => p.definitions)) {
      expect(Object.keys(definition).filter((k) => !allowed.has(k))).toEqual([])
      if (definition.narrative) {
        expect(Object.keys(definition.narrative).every((k) => ['form', 'presentation', 'status'].includes(k))).toBe(true)
      }
    }
  })

  it('resolves every subject, dependency and breadcrumb', () => {
    const keys = allSubjects(SAMPLE_PROJECT)
    expect(new Set(keys).size).toBe(keys.length)
    expect(keys).toHaveLength(1 + 2 + 9)
    for (const key of keys) {
      const subject = subjectOf(SAMPLE_PROJECT, key)
      expect(subject).not.toBeNull()
      expect(subjectTitle(subject!).length).toBeGreaterThan(0)
      expect(trail(SAMPLE_PROJECT, key).at(-1)).toBe(key)
    }
    const ids = new Set(SAMPLE_PROJECT.packs.map((p) => p.id))
    for (const pack of SAMPLE_PROJECT.packs) {
      for (const dependency of pack.dependencies) expect(ids.has(dependency)).toBe(true)
    }
  })
})
