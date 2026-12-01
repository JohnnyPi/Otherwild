/**
 * The offline proof in a real browser (VA.1-E; contracts §1, local-first): with every non-local request refused, the
 * built Studio loads and works, never tries to reach another host, carries the build's Content-Security-Policy, and
 * that policy itself refuses a fetch or an image from elsewhere before any request leaves the page.
 */
import { CONTENT_SECURITY_POLICY } from '../../src/offline/policy.ts'
import { expect, explorer, isLocal, openSample, openStudio, tab, test, treeRow } from './fixtures.ts'

test('loads and works with every non-local request refused, and asks for nothing from elsewhere', async ({
  page,
  guard,
  baseURL,
}) => {
  await openSample(page)
  await treeRow(page, 'Sample note').dblclick()
  await expect(tab(page, 'Sample note')).toHaveAttribute('aria-selected', 'true')
  await page.getByRole('button', { name: 'Shortcuts' }).click()
  await page.keyboard.press('Escape')

  const origin = new URL(baseURL!).origin
  expect(guard.requests.length, 'the page, its script, its style sheet and the icon').toBeGreaterThan(0)
  expect(guard.requests.filter((url) => !isLocal(url, origin))).toEqual([])
  // the guard checks again after the test that nothing was refused and nothing was logged
})

test('carries the build’s Content-Security-Policy, first in the head', async ({ page }) => {
  await openStudio(page)
  const policy = page.locator('head meta[http-equiv="Content-Security-Policy"]')
  await expect(policy).toHaveCount(1)
  await expect(policy).toHaveAttribute('content', CONTENT_SECURITY_POLICY)
  // before anything that loads: the build puts it first
  const first = await page.evaluate(() => document.head.firstElementChild?.getAttribute('http-equiv'))
  expect(first).toBe('Content-Security-Policy')
})

test('refuses a fetch and an image from another host by its policy, before anything leaves the page', async ({
  page,
  guard,
}) => {
  await openStudio(page)
  guard.allowConsole(/Content Security Policy|Refused to (connect|load)|Failed to fetch|net::ERR_BLOCKED_BY_CSP/i)
  const outcome = await page.evaluate(async () => {
    const violations: string[] = []
    document.addEventListener('securitypolicyviolation', (e) => violations.push(e.violatedDirective))
    let fetched: string
    try {
      await fetch('https://example.com/otherwild-studio-should-never-fetch-this')
      fetched = 'fetched'
    } catch {
      fetched = 'refused'
    }
    const image = await new Promise<string>((resolve) => {
      const img = new Image()
      img.onload = () => resolve('loaded')
      img.onerror = () => resolve('refused')
      img.src = 'https://example.com/otherwild-studio-should-never-load-this.png'
    })
    // violation events are queued; give them a moment
    await new Promise((resolve) => setTimeout(resolve, 100))
    return { fetched, image, violations }
  })
  expect(outcome.fetched).toBe('refused')
  expect(outcome.image).toBe('refused')
  expect(outcome.violations).toEqual(
    expect.arrayContaining([expect.stringMatching(/^connect-src/), expect.stringMatching(/^img-src/)]),
  )
  // the policy stopped both, so the network guard never saw them
  expect(guard.requests.filter((url) => url.includes('example.com'))).toEqual([])
})

test('keeps working after a reload, still asking for nothing from elsewhere', async ({ page }) => {
  await openSample(page)
  await page.reload()
  await expect(page.getByRole('button', { name: 'Open the sample project' })).toBeVisible()
  await page.getByRole('button', { name: 'Open the sample project' }).click()
  await expect(explorer(page).getByRole('treeitem')).toHaveCount(12)
})
