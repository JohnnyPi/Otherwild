import { defineConfig, devices } from '@playwright/test'

/**
 * The end-to-end tests (VA.1-E): Chromium against the **built** Studio, served by `vite preview` on the loopback
 * interface with the build's offline policy. `npm run test:e2e` builds first (the web server's command), so it always
 * tests what `npm run build` makes. Every non-local request is refused by the tests' guard (`tests/e2e/fixtures.ts`).
 * Browsers are installed once with `npm run test:e2e:install`; nothing is downloaded while the tests run.
 */
const port = 4174

export default defineConfig({
  testDir: './tests/e2e',
  outputDir: './test-results',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: 0,
  reporter: [['list'], ['html', { open: 'never', outputFolder: './playwright-report' }]],
  use: {
    baseURL: `http://127.0.0.1:${port}`,
    trace: 'retain-on-failure',
    serviceWorkers: 'block',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 900 } } }],
  webServer: {
    command: 'npm run build && npm run preview',
    url: `http://127.0.0.1:${port}`,
    reuseExistingServer: false,
    timeout: 180_000,
    stdout: 'ignore',
    stderr: 'pipe',
  },
})
