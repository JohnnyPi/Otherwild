import { describe, expect, it } from 'vitest'
import { editorVisible, initialShell, placement, shellReducer } from '../app/shellState'
import type { ShellAction, ShellState } from '../app/shellState'
import { plannedLabel, WORKSPACES } from '../app/workspaces'

const run = (state: ShellState, ...actions: ShellAction[]): ShellState => actions.reduce(shellReducer, state)

describe('the shell in a wide window', () => {
  it('docks the explorer and the inspector, and each hides on its own', () => {
    expect(placement(initialShell, 'wide', 'explorer')).toBe('docked')
    expect(placement(initialShell, 'wide', 'inspector')).toBe('docked')
    const state = run(initialShell, { type: 'togglePanel', panel: 'explorer', mode: 'wide' })
    expect(placement(state, 'wide', 'explorer')).toBe('hidden')
    expect(placement(state, 'wide', 'inspector')).toBe('docked')
    expect(editorVisible(state, 'wide')).toBe(true)
  })
})

describe('the shell in an intermediate window', () => {
  it('opens one side panel at a time over the editor', () => {
    expect(placement(initialShell, 'intermediate', 'explorer')).toBe('hidden')
    let state = run(initialShell, { type: 'togglePanel', panel: 'explorer', mode: 'intermediate' })
    expect(placement(state, 'intermediate', 'explorer')).toBe('overlay')
    state = run(state, { type: 'togglePanel', panel: 'inspector', mode: 'intermediate' })
    expect(placement(state, 'intermediate', 'explorer')).toBe('hidden')
    expect(placement(state, 'intermediate', 'inspector')).toBe('overlay')
    state = run(state, { type: 'closeOverlay' })
    expect(placement(state, 'intermediate', 'inspector')).toBe('hidden')
  })

  it('keeps a pinned panel docked while the other opens over the editor', () => {
    let state = run(
      initialShell,
      { type: 'togglePanel', panel: 'inspector', mode: 'intermediate' },
      { type: 'pin', panel: 'inspector' },
    )
    expect(placement(state, 'intermediate', 'inspector')).toBe('docked')
    state = run(state, { type: 'togglePanel', panel: 'explorer', mode: 'intermediate' })
    expect(placement(state, 'intermediate', 'explorer')).toBe('overlay')
    expect(placement(state, 'intermediate', 'inspector')).toBe('docked')

    // toggling the pinned panel unpins and hides it
    state = run(state, { type: 'togglePanel', panel: 'inspector', mode: 'intermediate' })
    expect(placement(state, 'intermediate', 'inspector')).toBe('hidden')
    expect(state.pinned).toBeNull()
  })
})

describe('the shell in a compact window', () => {
  it('shows one surface, the editor first', () => {
    expect(editorVisible(initialShell, 'compact')).toBe(true)
    expect(placement(initialShell, 'compact', 'explorer')).toBe('hidden')
    let state = run(initialShell, { type: 'togglePanel', panel: 'explorer', mode: 'compact' })
    expect(placement(state, 'compact', 'explorer')).toBe('docked')
    expect(editorVisible(state, 'compact')).toBe(false)
    state = run(state, { type: 'showSurface', surface: 'inspector' })
    expect(placement(state, 'compact', 'explorer')).toBe('hidden')
    expect(placement(state, 'compact', 'inspector')).toBe('docked')
    state = run(state, { type: 'showSurface', surface: 'editor' })
    expect(editorVisible(state, 'compact')).toBe(true)
  })
})

describe('the shell across layouts', () => {
  it('keeps each layout as it was left when the window crosses a breakpoint and back', () => {
    const state = run(
      initialShell,
      { type: 'togglePanel', panel: 'explorer', mode: 'wide' },
      { type: 'togglePanel', panel: 'inspector', mode: 'intermediate' },
      { type: 'showSurface', surface: 'explorer' },
    )
    expect(placement(state, 'wide', 'explorer')).toBe('hidden')
    expect(placement(state, 'wide', 'inspector')).toBe('docked')
    expect(placement(state, 'intermediate', 'inspector')).toBe('overlay')
    expect(placement(state, 'compact', 'explorer')).toBe('docked')
  })

  it('opens only workspaces that work, and labels the rest with their phase', () => {
    const planned = WORKSPACES.find((w) => !w.available)!
    expect(run(initialShell, { type: 'selectWorkspace', workspace: planned.id })).toBe(initialShell)
    expect(WORKSPACES.filter((w) => w.available).map((w) => w.id)).toEqual(['project'])
    expect(plannedLabel(WORKSPACES.find((w) => w.id === 'fiction')!)).toBe('Planned for VA.7')
    expect(plannedLabel(WORKSPACES.find((w) => w.id === 'characters')!)).toBe('Planned, not yet scheduled')

    const shown = run(initialShell, { type: 'showSurface', surface: 'inspector' }, { type: 'selectWorkspace', workspace: 'project' })
    expect(shown.surface).toBe('editor')
  })

  it('collapses and expands the problems panel', () => {
    expect(initialShell.problemsOpen).toBe(true)
    expect(run(initialShell, { type: 'toggleProblems' }).problemsOpen).toBe(false)
  })
})
