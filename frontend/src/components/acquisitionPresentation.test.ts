import { describe, expect, it } from 'vitest'
import { formatCraftDuration, shouldDisplayRestock } from './acquisitionPresentation'

describe('acquisition presentation rules', () => {
  it.each([
    [30, '30s'],
    [90, '1m 30s'],
    [2730, '45m 30s'],
    [3600, '1h'],
    [4500, '1h 15m'],
    [7385, '2h 3m 5s'],
  ])('formats %i seconds as %s', (seconds, expected) => {
    expect(formatCraftDuration(seconds)).toBe(expected)
  })

  it('only exposes useful restock values', () => {
    expect(shouldDisplayRestock(0)).toBe(true)
    expect(shouldDisplayRestock(100)).toBe(true)
    expect(shouldDisplayRestock(101)).toBe(false)
    expect(shouldDisplayRestock(385000)).toBe(false)
    expect(shouldDisplayRestock(null)).toBe(false)
  })

})
