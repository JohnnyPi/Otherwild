// @vitest-environment jsdom

import { fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { Shell } from '../app/Shell'

describe('the Studio shell', () => {
  it('has every region as a labelled landmark in a wide window', () => {
    render(<Shell width={1440} />)
    expect(screen.getByRole('banner')).toHaveTextContent('Otherwild Studio')
    expect(screen.getByRole('navigation', { name: 'Workspaces' })).toBeInTheDocument()
    expect(screen.getByRole('complementary', { name: 'Explorer' })).toBeInTheDocument()
    expect(screen.getByRole('main')).toHaveTextContent('Project')
    expect(screen.getByRole('complementary', { name: 'Inspector' })).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Problems' })).toBeInTheDocument()
    expect(screen.getByRole('contentinfo')).toHaveTextContent('Local only')
  })

  it('offers only the Project workspace, and lists the others with their phase but no control', () => {
    render(<Shell width={1440} />)
    const nav = screen.getByRole('navigation', { name: 'Workspaces' })
    expect(screen.getByRole('button', { name: 'Project' })).toHaveAttribute('aria-current', 'page')
    expect(nav).toHaveTextContent('Planned for VA.7')
    expect(screen.queryByRole('button', { name: /Fiction/ })).toBeNull()
    expect(screen.getByRole('list', { name: 'Planned' })).toBeInTheDocument()
  })

  it('hides and shows side panels from the top bar', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    const toggle = screen.getByRole('button', { name: 'Explorer' })
    expect(toggle).toHaveAttribute('aria-pressed', 'true')
    await user.click(toggle)
    expect(screen.queryByRole('complementary', { name: 'Explorer' })).toBeNull()
    expect(toggle).toHaveAttribute('aria-pressed', 'false')
    expect(screen.getByRole('complementary', { name: 'Inspector' })).toBeInTheDocument()
  })

  it('collapses the problems panel and says so', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    const toggle = screen.getByRole('button', { name: 'Problems' })
    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByText(/nothing has been validated/)).toBeInTheDocument()
    await user.click(toggle)
    expect(toggle).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByText(/nothing has been validated/)).toBeNull()
  })

  it('opens a side panel over the editor in an intermediate window, and Escape closes it', async () => {
    const user = userEvent.setup()
    render(<Shell width={1100} />)
    expect(screen.queryByRole('complementary', { name: 'Explorer' })).toBeNull()
    expect(screen.getByRole('main')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Explorer' }))
    const explorer = screen.getByRole('complementary', { name: 'Explorer' })
    expect(explorer).toHaveClass('dock--overlay')
    fireEvent.keyDown(explorer, { key: 'Escape' })
    expect(screen.queryByRole('complementary', { name: 'Explorer' })).toBeNull()

    await user.click(screen.getByRole('button', { name: 'Inspector' }))
    await user.click(screen.getByRole('button', { name: 'Pin inspector' }))
    expect(screen.getByRole('complementary', { name: 'Inspector' })).toHaveClass('dock--docked')
  })

  it('shows one surface at a time in a compact window', async () => {
    const user = userEvent.setup()
    render(<Shell width={600} />)
    const surfaces = screen.getByRole('group', { name: 'Surface' })
    expect(surfaces).toBeInTheDocument()
    expect(screen.queryByRole('group', { name: 'Side panels' })).toBeNull()
    expect(screen.getByRole('main')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Explorer' }))
    expect(screen.getByRole('complementary', { name: 'Explorer' })).toBeInTheDocument()
    expect(screen.queryByRole('main')).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Editor' }))
    expect(screen.getByRole('main')).toBeInTheDocument()
  })

  it('links to nothing outside the app', () => {
    const { container } = render(<Shell width={1440} />)
    expect(container.querySelectorAll('a[href^="http"], img[src^="http"], link[href^="http"]')).toHaveLength(0)
  })
})
