import { defineConfig } from 'vitest/config'
import type { Plugin } from 'vite'
import react from '@vitejs/plugin-react'
import { remoteReferencesInCss, remoteReferencesInHtml, withPolicy } from './src/offline/policy.ts'

/**
 * The offline guard (VA.1-D, `src/offline/policy.ts`): the build writes the Content-Security-Policy into the page,
 * then fails if the page or a style sheet it emits points at another host.
 */
function offlineGuard(): Plugin {
  return {
    name: 'otherwild-offline-guard',
    apply: 'build',
    enforce: 'post',
    transformIndexHtml: (html) => withPolicy(html),
    generateBundle(_options, bundle) {
      const found: string[] = []
      for (const [file, output] of Object.entries(bundle)) {
        if (output.type !== 'asset') continue
        const text = typeof output.source === 'string' ? output.source : new TextDecoder().decode(output.source)
        const remote = file.endsWith('.html')
          ? remoteReferencesInHtml(text)
          : file.endsWith('.css')
            ? remoteReferencesInCss(text)
            : []
        for (const url of remote) found.push(`${file}: ${url}`)
      }
      if (found.length > 0) {
        this.error(`The build would load from other hosts, which the Studio never does:\n  ${found.join('\n  ')}`)
      }
    },
  }
}

export default defineConfig({
  plugins: [react(), offlineGuard()],

  server: {
    host: '127.0.0.1',
    port: 5174,
    strictPort: true,
  },

  preview: {
    host: '127.0.0.1',
    port: 4174,
    strictPort: true,
  },

  test: {
    environment: 'node',
    globals: false,
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
    clearMocks: true,
    restoreMocks: true,
  },
})
