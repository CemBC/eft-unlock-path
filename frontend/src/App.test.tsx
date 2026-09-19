import { render, screen, cleanup } from '@testing-library/react'
import { afterEach, expect, it } from 'vitest'
import App from './App'

afterEach(cleanup)

it('renders the application shell', () => {
  render(<App />)

  expect(screen.getByRole('main')).toBeDefined()
  expect(screen.getByRole('heading', { name: 'EFT Unlock Path', level: 1 })).toBeDefined()
})
