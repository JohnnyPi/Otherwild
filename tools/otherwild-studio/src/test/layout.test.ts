import { describe, expect, it } from 'vitest'
import { INTERMEDIATE_FROM, layoutFor, WIDE_FROM } from '../app/layout'

describe('layoutFor', () => {
  it('docks all three columns from 1280 px', () => {
    expect(WIDE_FROM).toBe(1280)
    expect(layoutFor(1280)).toBe('wide')
    expect(layoutFor(2560)).toBe('wide')
  })

  it('opens side panels over the editor from 900 to 1279 px', () => {
    expect(INTERMEDIATE_FROM).toBe(900)
    expect(layoutFor(1279)).toBe('intermediate')
    expect(layoutFor(900)).toBe('intermediate')
  })

  it('shows one surface at a time below 900 px', () => {
    expect(layoutFor(899)).toBe('compact')
    expect(layoutFor(360)).toBe('compact')
    expect(layoutFor(0)).toBe('compact')
  })

  it('treats a width that cannot be measured as wide', () => {
    expect(layoutFor(Number.NaN)).toBe('wide')
    expect(layoutFor(Number.POSITIVE_INFINITY)).toBe('wide')
  })
})
