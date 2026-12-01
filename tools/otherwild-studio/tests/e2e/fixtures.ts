/**
 * The end-to-end tests' fixture (VA.1-E): every test runs against the built Studio (`npm run build`, served by
 * `vite preview` with its offline policy) in a browser whose every non-local request is refused. The guard records
 * what it refused, and anything the page logs as a warning or an error, and fails the test if either list isn't empty
 * at the end. A test that provokes an error on purpose (the offline proof's deliberate fetch) says which with
 * `allowConsole`.
 */
import { test as base, expect, type Locator, type Page } from '@playwright/test'

/** What the guard saw during a test. */
export interface Guard {
  /** Every request the page made, in order (data and blob URLs never reach the network and aren't listed). */
  readonly requests: string[]
  /** The non-local requests it refused: should stay empty, because the Studio never makes one. */
  readonly refused: string[]
  /** Warnings, errors and uncaught exceptions from the page. */
  readonly problems: string[]
  /** Lets console problems matching this through, for a test that causes them on purpose. */
  allowConsole(pattern: RegExp): void
}

/** Whether a URL is the page's own origin: the preview server on the loopback interface. */
export function isLocal(url: string, origin: string): boolean {
  if (url.startsWith('data:') || url.startsWith('blob:')) return true
  try {
    return new URL(url).origin === origin
  } catch {
    return false
  }
}

export const test = base.extend<{ guard: Guard }>({
  guard: [
    async ({ context, page, baseURL }, provide) => {
      const origin = new URL(baseURL ?? 'http://127.0.0.1:4174').origin
      const requests: string[] = []
      const refused: string[] = []
      const problems: string[] = []
      const allowed: RegExp[] = []

      await context.route('**/*', async (route) => {
        const url = route.request().url()
        requests.push(url)
        if (isLocal(url, origin)) await route.continue()
        else {
          refused.push(url)
          await route.abort('blockedbyclient')
        }
      })
      await context.routeWebSocket(/.*/, (ws) => {
        refused.push(ws.url())
        void ws.close()
      })
      page.on('console', (message) => {
        const type = message.type()
        if (type !== 'warning' && type !== 'error') return
        const text = `${type}: ${message.text()}`
        if (!allowed.some((pattern) => pattern.test(text))) problems.push(text)
      })
      page.on('pageerror', (error) => problems.push(`uncaught: ${error.message}`))

      await provide({ requests, refused, problems, allowConsole: (pattern) => allowed.push(pattern) })

      expect(refused, 'non-local requests the Studio tried to make').toEqual([])
      expect(problems, 'warnings and errors from the page').toEqual([])
    },
    { auto: true },
  ],
})

export { expect }

// ---------- the Studio, as a user finds it ----------

/** Opens the Studio at a window width (the height stays a laptop's). */
export async function openStudio(page: Page, width = 1440): Promise<void> {
  await page.setViewportSize({ width, height: 900 })
  await page.goto('/')
  await expect(page.getByRole('banner')).toContainText('Otherwild Studio')
}

/** Opens the Studio and its sample project. */
export async function openSample(page: Page, width = 1440): Promise<void> {
  await openStudio(page, width)
  await page.getByRole('button', { name: 'Open the sample project' }).click()
  await expect(page.getByRole('tab', { name: 'Sample project' })).toHaveAttribute('aria-selected', 'true')
}

export const explorer = (page: Page): Locator => page.getByRole('complementary', { name: 'Explorer' })
export const inspector = (page: Page): Locator => page.getByRole('complementary', { name: 'Inspector' })
export const treeItem = (page: Page, name: string): Locator =>
  explorer(page).getByRole('treeitem', { name, exact: true })
/** A tree item's own row, which takes the clicks (the item also holds its children's rows). */
export const treeRow = (page: Page, name: string): Locator => treeItem(page, name).locator(':scope > .tree-row')
export const tab = (page: Page, name: string): Locator => page.getByRole('tab', { name, exact: true })
export const tabTitles = (page: Page): Promise<string[]> => page.getByRole('tab').allTextContents()
