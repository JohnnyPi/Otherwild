// @vitest-environment jsdom

import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { ErrorBoundary } from '../app/ErrorBoundary'

let broken = true

function Fragile({ label }: { readonly label: string }) {
  if (broken) throw new Error(`${label} could not be drawn`)
  return <p>{label} is fine</p>
}

describe('the error boundary', () => {
  it('shows what stopped working instead of the region, and the rest of the page stays', () => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
    broken = true
    render(
      <>
        <ErrorBoundary region="The inspector">
          <Fragile label="The panel" />
        </ErrorBoundary>
        <p>The rest of the Studio</p>
      </>,
    )
    expect(screen.getByRole('alert')).toHaveTextContent('The inspector stopped working.')
    expect(screen.getByRole('alert')).toHaveTextContent('The panel could not be drawn')
    expect(screen.getByText('The rest of the Studio')).toBeInTheDocument()
  })

  it('draws the region again on Try again', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
    const user = userEvent.setup()
    broken = true
    render(
      <ErrorBoundary region="The editor">
        <Fragile label="The tab" />
      </ErrorBoundary>,
    )
    expect(screen.getByRole('alert')).toBeInTheDocument()
    broken = false
    await user.click(screen.getByRole('button', { name: 'Try again' }))
    expect(screen.queryByRole('alert')).toBeNull()
    expect(screen.getByText('The tab is fine')).toBeInTheDocument()
  })

  it('tries again by itself when its subject changes', () => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
    broken = true
    const { rerender } = render(
      <ErrorBoundary region="The editor" resetKey="def:a">
        <Fragile label="Tab A" />
      </ErrorBoundary>,
    )
    expect(screen.getByRole('alert')).toBeInTheDocument()
    broken = false
    rerender(
      <ErrorBoundary region="The editor" resetKey="def:b">
        <Fragile label="Tab B" />
      </ErrorBoundary>,
    )
    expect(screen.queryByRole('alert')).toBeNull()
    expect(screen.getByText('Tab B is fine')).toBeInTheDocument()
  })
})
