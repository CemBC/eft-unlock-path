import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { LoyaltyLevelIcon } from './LoyaltyLevelIcon'

afterEach(cleanup)

describe('LoyaltyLevelIcon', () => {
  it.each([1, 2, 3, 4])('uses the supplied loyalty-%i.png asset', (level) => {
    render(<LoyaltyLevelIcon level={level} />)
    const icon = screen.getByRole('img', { name: `Loyalty level ${level}` })
    expect(icon.getAttribute('src')).toContain(`loyalty-${level}.png`)
    expect(icon.textContent).toBe('')
  })

  it('fails safely for an unsupported loyalty level', () => {
    const { container } = render(<LoyaltyLevelIcon level={5} />)
    expect(container.childElementCount).toBe(0)
  })
})
