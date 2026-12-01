/**
 * The Studio from the keyboard, in a real browser (VA.1-E): the explorer tree, the tabs, focus return, F6, the
 * scoped shortcuts and the shortcut list. Real key events go through the browser here, so these also prove what
 * jsdom can't: that Alt+← never leaves the page and that the browser's own handling of the keys is kept out.
 */
import {
  expect,
  explorer,
  inspector,
  openSample,
  openStudio,
  tab,
  tabTitles,
  test,
  treeItem,
  treeRow,
} from './fixtures.ts'

test('moves through the explorer tree: arrows, Right and Left, type-ahead, Space selects and Enter opens', async ({
  page,
}) => {
  await openSample(page)
  await expect(page.getByRole('tree', { name: 'Project contents' })).toBeVisible()
  await treeRow(page, 'Sample project').click()
  await page.keyboard.press('ArrowDown')
  await expect(treeItem(page, 'Sample pack')).toBeFocused()
  await expect(treeItem(page, 'Sample pack')).toHaveAttribute('tabindex', '0')
  await expect(treeItem(page, 'Sample project')).toHaveAttribute('tabindex', '-1')

  await page.keyboard.press('ArrowLeft')
  await expect(treeItem(page, 'Sample pack')).toHaveAttribute('aria-expanded', 'false')
  await expect(explorer(page).getByRole('treeitem', { name: 'Sample note', exact: true })).toHaveCount(0)
  await page.keyboard.press('ArrowRight')
  await page.keyboard.press('ArrowRight')
  await expect(treeItem(page, 'Sample note')).toBeFocused()

  // a first letter moves to the next row starting with it
  await page.keyboard.press('b')
  await expect(treeItem(page, 'Battery')).toBeFocused()
  await page.keyboard.press('Home')
  await expect(treeItem(page, 'Sample project')).toBeFocused()
  await page.keyboard.press('ArrowDown')
  await page.keyboard.press('ArrowDown')

  // moving isn't selecting: Space selects, and only Enter opens a tab
  await expect(treeItem(page, 'Sample note')).toHaveAttribute('aria-selected', 'false')
  await page.keyboard.press(' ')
  await expect(treeItem(page, 'Sample note')).toHaveAttribute('aria-selected', 'true')
  await expect(inspector(page)).toContainText('fixture.sample:NAR-DOC-0001')
  await expect(page.getByRole('tab')).toHaveCount(1)
  await page.keyboard.press('Enter')
  await expect(tab(page, 'Sample note')).toHaveAttribute('aria-selected', 'true')
  await expect(treeItem(page, 'Sample note')).toBeFocused()
})

test('moves between tabs with the arrow keys, Home and End, and Delete closes the focused one', async ({ page }) => {
  await openSample(page)
  await treeRow(page, 'Sample pack').dblclick()
  await treeRow(page, 'Reference pack').dblclick()
  expect(await tabTitles(page)).toEqual(['Sample project', 'Sample pack', 'Reference pack'])

  await tab(page, 'Reference pack').click()
  await page.keyboard.press('ArrowRight')
  await expect(tab(page, 'Sample project')).toBeFocused()
  await expect(tab(page, 'Sample project')).toHaveAttribute('aria-selected', 'true')
  await page.keyboard.press('End')
  await page.keyboard.press('ArrowLeft')
  await expect(tab(page, 'Sample pack')).toBeFocused()
  await page.keyboard.press('Delete')
  expect(await tabTitles(page)).toEqual(['Sample project', 'Reference pack'])
  await expect(page.getByRole('tab', { selected: true })).toBeFocused()
})

test('puts focus on a tab when × closes the focused one, and when Back runs out', async ({ page }) => {
  await openSample(page)
  await expect(tab(page, 'Sample project')).toBeFocused()
  await treeRow(page, 'Sample pack').dblclick()
  await page.getByTitle('Close Sample pack (Delete)').click()
  expect(await tabTitles(page)).toEqual(['Sample project'])
  await expect(tab(page, 'Sample project')).toBeFocused()

  const back = page.getByRole('button', { name: 'Back' })
  await back.click()
  await expect(tab(page, 'Sample pack')).toHaveAttribute('aria-selected', 'true')
  await back.click()
  await expect(back).toBeDisabled()
  await expect(tab(page, 'Sample project')).toBeFocused()
})

test('moves focus into a panel opened over the editor, and back to its toggle when it closes', async ({ page }) => {
  await openSample(page, 1100)
  const toggle = page.getByRole('button', { name: 'Explorer' })
  await toggle.click()
  await expect(treeItem(page, 'Sample project')).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(explorer(page)).toHaveCount(0)
  await expect(toggle).toBeFocused()

  // opening something from the panel closes it and puts focus on the new tab
  await toggle.click()
  await page.keyboard.press('ArrowDown')
  await page.keyboard.press('ArrowDown')
  await page.keyboard.press('Enter')
  await expect(explorer(page)).toHaveCount(0)
  await expect(tab(page, 'Sample note')).toBeFocused()
})

test('opens from the compact explorer with Enter and lands on the new tab', async ({ page }) => {
  await openSample(page, 600)
  await page.getByRole('button', { name: 'Explorer' }).click()
  await treeRow(page, 'Sample project').click()
  await page.keyboard.press('ArrowDown')
  await page.keyboard.press('ArrowDown')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('main')).toBeVisible()
  await expect(tab(page, 'Sample note')).toBeFocused()
})

test('moves between regions with F6 and Shift+F6, in focus order', async ({ page }) => {
  await openSample(page)
  await expect(tab(page, 'Sample project')).toBeFocused()
  await page.keyboard.press('F6')
  await expect(page.getByRole('tabpanel')).toBeFocused()
  await page.keyboard.press('F6')
  await expect(inspector(page).getByRole('button', { name: 'Open Sample project' })).toBeFocused()
  await page.keyboard.press('F6')
  await expect(page.getByRole('button', { name: 'Problems' })).toBeFocused()
  await page.keyboard.press('F6')
  await expect(page.getByRole('button', { name: 'Explorer' })).toBeFocused()
  await page.keyboard.press('F6')
  await page.keyboard.press('F6')
  await expect(treeItem(page, 'Sample project')).toBeFocused()
  await page.keyboard.press('Shift+F6')
  await expect(page.getByRole('button', { name: 'Project', exact: true })).toBeFocused()
})

test('answers Ctrl+S itself, goes Back and Forward with Alt and the arrows without leaving, and Alt+↑ only in the editor', async ({
  page,
}) => {
  await openSample(page)
  const url = page.url()
  await page.keyboard.press('Control+s')
  await expect(page.getByRole('contentinfo')).toContainText(
    'Ctrl+S: nothing was saved. The sample project is a fixture.',
  )

  await treeRow(page, 'Sample pack').dblclick()
  await page.keyboard.press('Alt+ArrowLeft')
  await expect(tab(page, 'Sample project')).toHaveAttribute('aria-selected', 'true')
  await page.keyboard.press('Alt+ArrowRight')
  await expect(tab(page, 'Sample pack')).toHaveAttribute('aria-selected', 'true')

  // with nothing left to go Back to, Alt+← still stays in the Studio
  await page.keyboard.press('Alt+ArrowLeft')
  await page.keyboard.press('Alt+ArrowLeft')
  await page.keyboard.press('Alt+ArrowLeft')
  await expect(page.getByRole('button', { name: 'Back' })).toBeDisabled()
  expect(page.url()).toBe(url)
  await expect(page.getByRole('banner')).toContainText('Fixture: nothing is saved')

  await page.keyboard.press('Alt+ArrowRight')
  await treeRow(page, 'Sample note').dblclick()
  await page.keyboard.press('Alt+ArrowUp')
  await expect(tab(page, 'Sample note')).toHaveAttribute('aria-selected', 'true')
  await tab(page, 'Sample note').click()
  await page.keyboard.press('Alt+ArrowUp')
  await expect(tab(page, 'Sample pack')).toHaveAttribute('aria-selected', 'true')
})

test('lists the shortcuts from the top bar or F1, and gives focus back when the list closes', async ({ page }) => {
  await openStudio(page)
  const button = page.getByRole('button', { name: 'Shortcuts' })
  await button.click()
  const help = page.getByRole('region', { name: 'Keyboard shortcuts' })
  await expect(help).toBeFocused()
  await expect(help).toContainText('Alt+← / Alt+→')
  await expect(button).toHaveAttribute('aria-expanded', 'true')
  await page.keyboard.press('Escape')
  await expect(help).toHaveCount(0)
  await expect(button).toBeFocused()

  await page.getByRole('button', { name: 'Problems' }).click()
  await page.keyboard.press('F1')
  await expect(help).toBeFocused()
  await page.keyboard.press('F1')
  await expect(help).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Problems' })).toBeFocused()
})

test('shows focus and selection differently', async ({ page }) => {
  await openSample(page)
  await treeRow(page, 'Battery').click()
  await page.keyboard.press('ArrowUp')
  const selected = treeItem(page, 'Battery').locator(':scope > .tree-row')
  const focused = treeItem(page, 'Flashlight').locator(':scope > .tree-row')
  await expect(treeItem(page, 'Flashlight')).toBeFocused()
  await expect(treeItem(page, 'Battery')).toHaveAttribute('aria-selected', 'true')
  const look = (row: typeof selected) =>
    row.evaluate((el) => {
      const s = getComputedStyle(el)
      const item = el.parentElement ? getComputedStyle(el.parentElement) : s
      return [s.backgroundColor, s.outlineStyle, s.outlineColor, s.boxShadow, item.outlineStyle, item.boxShadow].join(
        ' | ',
      )
    })
  expect(await look(selected)).not.toBe(await look(focused))
})
