// @vitest-environment jsdom

import { fireEvent, render, screen, within } from '@testing-library/react'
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

const explorer = () => within(screen.getByRole('complementary', { name: 'Explorer' }))
const inspector = () => within(screen.getByRole('complementary', { name: 'Inspector' }))
const treeItem = (name: string) => explorer().getByRole('treeitem', { name })
/** A tree item's own row, which takes the clicks (the item also holds its children's rows). */
const treeRow = (name: string) => treeItem(name).querySelector<HTMLElement>(':scope > .tree-row')!
const tab = (name: string) => screen.getByRole('tab', { name })
const tabTitles = () => screen.getAllByRole('tab').map((t) => t.textContent)

describe('the Studio shell with the sample project', () => {
  it('offers the sample project, and labels it a fixture everywhere once it is open', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    await user.click(screen.getByRole('button', { name: 'Open the sample project' }))
    expect(screen.getByRole('banner')).toHaveTextContent(/Sample project\s*Fixture/)
    expect(screen.getByRole('banner')).toHaveTextContent('Fixture: nothing is saved')
    expect(screen.getByRole('contentinfo')).toHaveTextContent('Sample project (fixture)')
    expect(tab('Sample project')).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tabpanel')).toHaveTextContent(/isn.t read from your files/)
    expect(screen.getByRole('complementary', { name: 'Explorer' })).toHaveTextContent('Fixture')
    // the project, its two packs and their nine definitions
    expect(explorer().getAllByRole('treeitem')).toHaveLength(12)
  })

  it('selects on a click without opening anything, and opens on a double-click or with Open', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    await user.click(screen.getByRole('button', { name: 'Open the sample project' }))
    await user.click(treeRow('Sample note'))
    expect(treeItem('Sample note')).toHaveAttribute('aria-selected', 'true')
    expect(inspector().getByText('fixture.sample:NAR-DOC-0001')).toBeInTheDocument()
    expect(screen.getAllByRole('tab')).toHaveLength(1)
    expect(screen.getByRole('button', { name: 'Back' })).toBeDisabled()

    await user.dblClick(treeRow('Battery'))
    expect(tab('Battery')).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tabpanel')).toHaveTextContent('read-only dependency')

    await user.click(treeRow('Sample note'))
    await user.click(inspector().getByRole('button', { name: 'Open Sample note' }))
    expect(tabTitles()).toEqual(['Sample project', 'Battery', 'Sample note'])

    // opening it again focuses its tab rather than opening another
    await user.click(tab('Battery'))
    await user.dblClick(treeRow('Sample note'))
    expect(tabTitles()).toEqual(['Sample project', 'Battery', 'Sample note'])
    expect(tab('Sample note')).toHaveAttribute('aria-selected', 'true')
  })

  it('closes tabs with × or Delete, and Back brings back the closed tab, then the place before it', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    await user.click(screen.getByRole('button', { name: 'Open the sample project' }))
    await user.dblClick(treeRow('Sample pack'))
    await user.dblClick(within(screen.getByRole('tabpanel')).getByRole('button', { name: 'Sample email' }))
    expect(tab('Sample email')).toHaveAttribute('aria-selected', 'true')

    await user.click(screen.getByTitle('Close Sample project (Delete)'))
    expect(tabTitles()).toEqual(['Sample pack', 'Sample email'])

    await user.click(tab('Sample email'))
    await user.keyboard('{Delete}')
    expect(tabTitles()).toEqual(['Sample pack'])
    expect(tab('Sample pack')).toHaveFocus()

    const back = screen.getByRole('button', { name: 'Back' })
    await user.click(back)
    expect(tab('Sample email')).toHaveAttribute('aria-selected', 'true')
    await user.click(back)
    expect(tab('Sample pack')).toHaveAttribute('aria-selected', 'true')
    // the pack's tab comes back with the row that was selected when it was left
    expect(inspector().getByText('fixture.sample:NAR-DOC-0004')).toBeInTheDocument()
    const row = within(screen.getByRole('tabpanel')).getByRole('button', { name: 'Sample email' })
    expect(row).toHaveAttribute('aria-current', 'true')
    expect(screen.getByRole('button', { name: 'Forward' })).toBeEnabled()
  })

  it('moves between tabs with the arrow keys, Home and End', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    await user.click(screen.getByRole('button', { name: 'Open the sample project' }))
    await user.dblClick(treeRow('Sample pack'))
    await user.dblClick(treeRow('Reference pack'))
    expect(tabTitles()).toEqual(['Sample project', 'Sample pack', 'Reference pack'])

    await user.click(tab('Reference pack'))
    await user.keyboard('{ArrowRight}')
    expect(tab('Sample project')).toHaveFocus()
    expect(tab('Sample project')).toHaveAttribute('aria-selected', 'true')
    await user.keyboard('{End}{ArrowLeft}')
    expect(tab('Sample pack')).toHaveFocus()
    expect(tab('Sample pack')).toHaveAttribute('tabindex', '0')
    expect(tab('Sample project')).toHaveAttribute('tabindex', '-1')
    await user.keyboard('{Home}')
    expect(tab('Sample project')).toHaveAttribute('aria-selected', 'true')
  })

  it('keeps its tabs and the selection when the window crosses a breakpoint and back', async () => {
    const user = userEvent.setup()
    const { rerender } = render(<Shell width={1440} />)
    await user.click(screen.getByRole('button', { name: 'Open the sample project' }))
    await user.dblClick(treeRow('Sample note'))
    await user.click(treeRow('Battery'))

    rerender(<Shell width={600} />)
    expect(tab('Sample note')).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('contentinfo')).toHaveTextContent('Selected: Battery')

    rerender(<Shell width={1440} />)
    expect(tabTitles()).toEqual(['Sample project', 'Sample note'])
    expect(treeItem('Battery')).toHaveAttribute('aria-selected', 'true')
  })

  it('offers no sample project when the feature is off', () => {
    render(<Shell width={1440} features={{ sampleProject: false }} />)
    expect(screen.queryByRole('button', { name: /sample project/i })).toBeNull()
    expect(screen.getByRole('main')).toHaveTextContent('No project is open')
  })
})

describe('the Studio shell from the keyboard', () => {
  it('moves through the explorer tree: arrows, Right and Left, Space selects and Enter opens', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    await user.click(screen.getByRole('button', { name: 'Open the sample project' }))
    expect(screen.getByRole('tree', { name: 'Project contents' })).toBeInTheDocument()
    await user.click(treeRow('Sample project'))
    await user.keyboard('{ArrowDown}')
    expect(treeItem('Sample pack')).toHaveFocus()
    expect(treeItem('Sample pack')).toHaveAttribute('tabindex', '0')
    expect(treeItem('Sample project')).toHaveAttribute('tabindex', '-1')

    await user.keyboard('{ArrowLeft}')
    expect(treeItem('Sample pack')).toHaveAttribute('aria-expanded', 'false')
    expect(explorer().queryByRole('treeitem', { name: 'Sample note' })).toBeNull()
    await user.keyboard('{ArrowRight}{ArrowRight}')
    expect(treeItem('Sample note')).toHaveFocus()

    // moving isn't selecting: Space selects, and only Enter opens a tab
    expect(treeItem('Sample note')).toHaveAttribute('aria-selected', 'false')
    await user.keyboard(' ')
    expect(treeItem('Sample note')).toHaveAttribute('aria-selected', 'true')
    expect(inspector().getByText('fixture.sample:NAR-DOC-0001')).toBeInTheDocument()
    expect(screen.getAllByRole('tab')).toHaveLength(1)
    await user.keyboard('{Enter}')
    expect(tab('Sample note')).toHaveAttribute('aria-selected', 'true')
    expect(treeItem('Sample note')).toHaveFocus()
  })

  it('puts focus on a tab when × closes the focused one, and when Back runs out', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    await user.click(screen.getByRole('button', { name: 'Open the sample project' }))
    expect(tab('Sample project')).toHaveFocus()
    await user.dblClick(treeRow('Sample pack'))
    await user.click(screen.getByTitle('Close Sample pack (Delete)'))
    expect(tabTitles()).toEqual(['Sample project'])
    expect(tab('Sample project')).toHaveFocus()

    await user.click(screen.getByRole('button', { name: 'Back' }))
    expect(tab('Sample pack')).toHaveAttribute('aria-selected', 'true')
    await user.click(screen.getByRole('button', { name: 'Back' }))
    expect(screen.getByRole('button', { name: 'Back' })).toBeDisabled()
    expect(tab('Sample project')).toHaveFocus()
  })

  it('moves focus into a panel opened over the editor, and back to its toggle when it closes', async () => {
    const user = userEvent.setup()
    render(<Shell width={1100} />)
    await user.click(screen.getByRole('button', { name: 'Open the sample project' }))
    await user.click(screen.getByRole('button', { name: 'Explorer' }))
    expect(treeItem('Sample project')).toHaveFocus()
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('complementary', { name: 'Explorer' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Explorer' })).toHaveFocus()

    // opening something from the panel closes it and puts focus on the new tab
    await user.click(screen.getByRole('button', { name: 'Explorer' }))
    await user.keyboard('{ArrowDown}{ArrowDown}{Enter}')
    expect(screen.queryByRole('complementary', { name: 'Explorer' })).toBeNull()
    expect(tab('Sample note')).toHaveFocus()
  })

  it('moves between regions with F6 and Shift+F6, in focus order', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    await user.click(screen.getByRole('button', { name: 'Open the sample project' }))
    expect(tab('Sample project')).toHaveFocus()
    await user.keyboard('{F6}')
    expect(screen.getByRole('tabpanel')).toHaveFocus()
    await user.keyboard('{F6}')
    expect(inspector().getByRole('button', { name: 'Open Sample project' })).toHaveFocus()
    await user.keyboard('{F6}')
    expect(screen.getByRole('button', { name: 'Problems' })).toHaveFocus()
    await user.keyboard('{F6}')
    expect(screen.getByRole('button', { name: 'Explorer' })).toHaveFocus()
    await user.keyboard('{F6}{F6}')
    expect(treeItem('Sample project')).toHaveFocus()
    await user.keyboard('{Shift>}{F6}{/Shift}')
    expect(screen.getByRole('button', { name: 'Project' })).toHaveFocus()
  })

  it('answers Ctrl+S, goes Back and Forward with Alt and the arrows, and Alt+↑ only in the editor', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    await user.click(screen.getByRole('button', { name: 'Open the sample project' }))
    await user.keyboard('{Control>}s{/Control}')
    expect(screen.getByRole('contentinfo')).toHaveTextContent(
      'Ctrl+S: nothing was saved. The sample project is a fixture.',
    )

    await user.dblClick(treeRow('Sample pack'))
    await user.keyboard('{Alt>}{ArrowLeft}{/Alt}')
    expect(tab('Sample project')).toHaveAttribute('aria-selected', 'true')
    await user.keyboard('{Alt>}{ArrowRight}{/Alt}')
    expect(tab('Sample pack')).toHaveAttribute('aria-selected', 'true')

    await user.dblClick(treeRow('Sample note'))
    await user.keyboard('{Alt>}{ArrowUp}{/Alt}')
    expect(tab('Sample note')).toHaveAttribute('aria-selected', 'true')
    await user.click(tab('Sample note'))
    await user.keyboard('{Alt>}{ArrowUp}{/Alt}')
    expect(tab('Sample pack')).toHaveAttribute('aria-selected', 'true')
  })

  it('lists the shortcuts from the top bar or F1, and gives focus back when the list closes', async () => {
    const user = userEvent.setup()
    render(<Shell width={1440} />)
    const button = screen.getByRole('button', { name: 'Shortcuts' })
    await user.click(button)
    const help = screen.getByRole('region', { name: 'Keyboard shortcuts' })
    expect(help).toHaveFocus()
    expect(help).toHaveTextContent('Alt+← / Alt+→')
    expect(button).toHaveAttribute('aria-expanded', 'true')
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('region', { name: 'Keyboard shortcuts' })).toBeNull()
    expect(button).toHaveFocus()

    await user.click(screen.getByRole('button', { name: 'Problems' }))
    await user.keyboard('{F1}')
    expect(screen.getByRole('region', { name: 'Keyboard shortcuts' })).toHaveFocus()
    await user.keyboard('{F1}')
    expect(screen.queryByRole('region', { name: 'Keyboard shortcuts' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Problems' })).toHaveFocus()
  })
})
