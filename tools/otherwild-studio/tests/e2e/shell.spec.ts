/**
 * The shell in a real browser (VA.1-E): its landmarks, the three layouts as the window really resizes, and the
 * sample project's tabs, selection and Back. The component tests (`src/test/shell.test.tsx`) cover the same ground
 * in jsdom; these prove it on the built page, with real layout, real focus and the offline policy in force.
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

test.describe('the shell', () => {
  test('has every region as a labelled landmark in a wide window', async ({ page }) => {
    await openStudio(page)
    await expect(page).toHaveTitle('Otherwild Studio')
    await expect(page.getByRole('navigation', { name: 'Workspaces' })).toBeVisible()
    await expect(explorer(page)).toBeVisible()
    await expect(page.getByRole('main')).toContainText('Project')
    await expect(inspector(page)).toBeVisible()
    await expect(page.getByRole('region', { name: 'Problems' })).toBeVisible()
    await expect(page.getByRole('contentinfo')).toContainText('Local only')
  })

  test('offers only the Project workspace, and lists the others with their phase', async ({ page }) => {
    await openStudio(page)
    await expect(page.getByRole('button', { name: 'Project', exact: true })).toHaveAttribute('aria-current', 'page')
    await expect(page.getByRole('list', { name: 'Planned' })).toContainText('Planned for VA.7')
    await expect(page.getByRole('button', { name: /Fiction/ })).toHaveCount(0)
  })

  test('docks the three columns side by side in a wide window', async ({ page }) => {
    await openStudio(page, 1440)
    const left = await explorer(page).boundingBox()
    const middle = await page.getByRole('main').boundingBox()
    const right = await inspector(page).boundingBox()
    expect(left && middle && right, 'all three columns are laid out').toBeTruthy()
    expect(left!.x + left!.width).toBeLessThanOrEqual(middle!.x + 1)
    expect(middle!.x + middle!.width).toBeLessThanOrEqual(right!.x + 1)
  })

  test('opens a side panel over the editor in an intermediate window; Escape closes it and Pin docks it', async ({
    page,
  }) => {
    await openStudio(page, 1100)
    await expect(explorer(page)).toHaveCount(0)
    await page.getByRole('button', { name: 'Explorer' }).click()
    await expect(explorer(page)).toHaveClass(/dock--overlay/)
    await page.keyboard.press('Escape')
    await expect(explorer(page)).toHaveCount(0)

    await page.getByRole('button', { name: 'Inspector' }).click()
    await page.getByRole('button', { name: 'Pin inspector' }).click()
    await expect(inspector(page)).toHaveClass(/dock--docked/)
  })

  test('shows one surface at a time in a compact window', async ({ page }) => {
    await openStudio(page, 600)
    await expect(page.getByRole('group', { name: 'Surface' })).toBeVisible()
    await expect(page.getByRole('main')).toBeVisible()
    await page.getByRole('button', { name: 'Explorer' }).click()
    await expect(explorer(page)).toBeVisible()
    await expect(page.getByRole('main')).toHaveCount(0)
    await page.getByRole('button', { name: 'Editor' }).click()
    await expect(page.getByRole('main')).toBeVisible()
  })

  test('keeps its tabs and selection when the window is resized across both breakpoints and back', async ({ page }) => {
    await openSample(page, 1440)
    await treeRow(page, 'Sample note').dblclick()
    await treeRow(page, 'Battery').click()

    await page.setViewportSize({ width: 1100, height: 900 })
    await expect(explorer(page)).toHaveCount(0)
    await page.setViewportSize({ width: 600, height: 900 })
    await expect(page.getByRole('group', { name: 'Surface' })).toBeVisible()
    await expect(tab(page, 'Sample note')).toHaveAttribute('aria-selected', 'true')
    await expect(page.getByRole('contentinfo')).toContainText('Selected: Battery')

    await page.setViewportSize({ width: 1440, height: 900 })
    expect(await tabTitles(page)).toEqual(['Sample project', 'Sample note'])
    await expect(treeItem(page, 'Battery')).toHaveAttribute('aria-selected', 'true')
  })
})

test.describe('the sample project', () => {
  test('is labelled a fixture everywhere once it is open', async ({ page }) => {
    await openSample(page)
    await expect(page.getByRole('banner')).toContainText('Fixture: nothing is saved')
    await expect(page.getByRole('contentinfo')).toContainText('Sample project (fixture)')
    await expect(explorer(page)).toContainText('Fixture')
    // the project, its two packs and their nine definitions
    await expect(explorer(page).getByRole('treeitem')).toHaveCount(12)
  })

  test('selects on a click, opens on a double-click or with Open, and focuses a tab already open', async ({ page }) => {
    await openSample(page)
    await treeRow(page, 'Sample note').click()
    await expect(treeItem(page, 'Sample note')).toHaveAttribute('aria-selected', 'true')
    await expect(inspector(page)).toContainText('fixture.sample:NAR-DOC-0001')
    await expect(page.getByRole('tab')).toHaveCount(1)

    await treeRow(page, 'Battery').dblclick()
    await expect(tab(page, 'Battery')).toHaveAttribute('aria-selected', 'true')
    await expect(page.getByRole('tabpanel')).toContainText('read-only dependency')

    await treeRow(page, 'Sample note').click()
    await inspector(page).getByRole('button', { name: 'Open Sample note' }).click()
    expect(await tabTitles(page)).toEqual(['Sample project', 'Battery', 'Sample note'])

    await tab(page, 'Battery').click()
    await treeRow(page, 'Sample note').dblclick()
    expect(await tabTitles(page)).toEqual(['Sample project', 'Battery', 'Sample note'])
    await expect(tab(page, 'Sample note')).toHaveAttribute('aria-selected', 'true')
  })

  test('closes tabs, and Back brings back the closed tab with its selection; Forward is then open', async ({
    page,
  }) => {
    await openSample(page)
    await treeRow(page, 'Sample pack').dblclick()
    await page.getByRole('tabpanel').getByRole('button', { name: 'Sample email' }).dblclick()
    await expect(tab(page, 'Sample email')).toHaveAttribute('aria-selected', 'true')

    await page.getByTitle('Close Sample email (Delete)').click()
    expect(await tabTitles(page)).toEqual(['Sample project', 'Sample pack'])
    await expect(tab(page, 'Sample pack')).toBeFocused()

    const back = page.getByRole('button', { name: 'Back' })
    await back.click()
    await expect(tab(page, 'Sample email')).toHaveAttribute('aria-selected', 'true')
    await back.click()
    await expect(tab(page, 'Sample pack')).toHaveAttribute('aria-selected', 'true')
    await expect(inspector(page)).toContainText('fixture.sample:NAR-DOC-0004')
    await expect(page.getByRole('button', { name: 'Forward' })).toBeEnabled()
  })

  test('puts the editor back where it was scrolled when Back returns to a tab', async ({ page }) => {
    await openSample(page, 1440)
    await treeRow(page, 'Sample pack').dblclick()
    const panel = page.getByRole('tabpanel')
    // a short window with the problems panel folded away, so the pack's overview has to scroll
    await page.getByRole('button', { name: 'Problems' }).click()
    await page.setViewportSize({ width: 1440, height: 400 })
    const room = await panel.evaluate((el) => el.scrollHeight - el.clientHeight)
    test.skip(room < 10, 'the pack overview fits even a short window, so there is nothing to scroll')
    await panel.hover()
    await page.mouse.wheel(0, room)
    await expect.poll(() => panel.evaluate((el) => el.scrollTop)).toBeGreaterThan(0)
    const scrolled = await panel.evaluate((el) => el.scrollTop)

    await treeRow(page, 'Battery').dblclick()
    await expect(tab(page, 'Battery')).toHaveAttribute('aria-selected', 'true')
    await expect.poll(() => panel.evaluate((el) => el.scrollTop)).toBe(0)
    await page.getByRole('button', { name: 'Back' }).click()
    await expect(tab(page, 'Sample pack')).toHaveAttribute('aria-selected', 'true')
    await expect.poll(() => panel.evaluate((el) => el.scrollTop)).toBe(scrolled)
  })

  test('links to nothing outside the Studio', async ({ page }) => {
    await openSample(page)
    const outward = await page
      .locator('a[href^="http"], img[src^="http"], link[href^="http"], script[src^="http"]')
      .count()
    expect(outward).toBe(0)
  })
})
