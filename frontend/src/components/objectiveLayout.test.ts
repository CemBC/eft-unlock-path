import { describe, expect, it } from 'vitest'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'

const styles = readFileSync(resolve(process.cwd(), 'src/styles.css'), 'utf8')

describe('objective sidebar layout rules', () => {
  it('contains objective content and uses a vertical wrap-safe weapon list', () => {
    expect(styles).toMatch(/\.acquisition-details\s*\{[^}]*overflow-x:\s*hidden/)
    expect(styles).toMatch(/\.objective-card\s*\{[^}]*width:\s*100%[^}]*max-width:\s*100%[^}]*overflow-wrap:\s*anywhere/)
    expect(styles).toMatch(/\.allowed-weapon-list\s*\{[^}]*display:\s*grid[^}]*width:\s*100%[^}]*max-width:\s*100%/)
    expect(styles).not.toMatch(/\.allowed-weapon-list\s*\{[^}]*overflow-x:\s*(auto|scroll)/)
  })

  it('keeps seasonal semantic entities inline with word-level wrapping', () => {
    expect(styles).toMatch(/\.seasonal-semantic-text\s*\{[^}]*white-space:\s*normal[^}]*overflow-wrap:\s*normal[^}]*word-break:\s*normal/)
    expect(styles).toMatch(/\.seasonal-objective-text > \.seasonal-semantic-text\s*\{[^}]*flex:\s*1 1 auto/)
    expect(styles).toMatch(/\.seasonal-semantic-text \[data-semantic\]\s*\{[^}]*display:\s*inline[^}]*overflow-wrap:\s*normal[^}]*word-break:\s*normal/)
    expect(styles).not.toMatch(/\.seasonal-semantic-text[^}]*word-break:\s*break-all/)
  })
})

describe('acquisition method scroller layout rules', () => {
  it('keeps readable non-shrinking cards inside a horizontally scrollable row', () => {
    expect(styles).toMatch(/\.method-options\s*\{[^}]*max-width:\s*100%[^}]*overflow-x:\s*auto/)
    expect(styles).toMatch(/\.method-option\s*\{[^}]*min-width:\s*13rem[^}]*flex:\s*0 0 auto/)
    expect(styles).toMatch(/\.method-option strong, \.method-option small\s*\{[^}]*white-space:\s*normal[^}]*overflow-wrap:\s*break-word/)
    expect(styles).not.toMatch(/\.method-option strong, \.method-option small\s*\{[^}]*text-overflow:\s*ellipsis/)
  })
})
