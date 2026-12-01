/**
 * The Studio's offline guarantee (VA.1-D; contracts §1: local-first, no CDN, no telemetry). Two parts, both pure (no
 * DOM, no Node), so the build and the tests share them:
 *
 * - **The policy:** a Content-Security-Policy the build writes into the page. It lets the page load only from where it
 *   was served and connect nowhere else, so even a stray URL in a dependency can't fetch anything from another host.
 * - **The checks:** what the build looks for in the page and the style sheets it emits (scripts, links, images,
 *   `url()` and `@import` pointing at another host). Finding any fails the build.
 *
 * Script text isn't searched: libraries carry harmless URLs in strings (React's error links), and the policy is what
 * stops them being fetched. The dev server (`npm run dev`) runs without the policy, because React's fast refresh
 * needs an inline script there; the policy applies to the build and `npm run preview`.
 */

/** The policy's directives: everything from the page's own origin, images also as data URLs, nothing else. */
export const POLICY_DIRECTIVES: readonly string[] = [
  "default-src 'self'",
  "script-src 'self'",
  "style-src 'self'",
  "img-src 'self' data:",
  "font-src 'self'",
  "connect-src 'self'",
  "object-src 'none'",
  "base-uri 'none'",
  "form-action 'none'",
]

export const CONTENT_SECURITY_POLICY = POLICY_DIRECTIVES.join('; ')

const POLICY_META = `<meta http-equiv="Content-Security-Policy" content="${CONTENT_SECURITY_POLICY}" />`

/** The page with the policy as the first thing in its head (unchanged if it already has a policy). */
export function withPolicy(html: string): string {
  if (/http-equiv=["']Content-Security-Policy["']/i.test(html)) return html
  const head = /<head[^>]*>/i.exec(html)
  if (!head) throw new Error('The page has no <head> to put the Content-Security-Policy in.')
  const at = head.index + head[0].length
  return `${html.slice(0, at)}\n    ${POLICY_META}${html.slice(at)}`
}

/**
 * Whether a URL would be fetched from somewhere other than the page's own origin: anything with a scheme (http:,
 * https:, ws:, ftp: and the rest) or starting with `//`. Data and blob URLs stay in the page; relative and root
 * paths stay on the origin.
 */
export function isRemote(url: string): boolean {
  const u = url.trim().replace(/^['"]|['"]$/g, '')
  if (u.startsWith('//')) return true
  const scheme = /^([a-z][a-z0-9+.-]*):/i.exec(u)
  if (!scheme) return false
  return !['data', 'blob'].includes(scheme[1].toLowerCase())
}

/** The remote URLs a page loads or links to: `src`, `href`, `srcset`, `poster`, `data` and `action` attributes. */
export function remoteReferencesInHtml(html: string): readonly string[] {
  const found: string[] = []
  const attribute = /\s(src|href|srcset|poster|data|action)\s*=\s*("([^"]*)"|'([^']*)'|([^\s>]+))/gi
  for (const match of html.matchAll(attribute)) {
    const value = match[3] ?? match[4] ?? match[5] ?? ''
    // srcset lists URLs with sizes ("a.png 1x, b.png 2x")
    const urls =
      match[1].toLowerCase() === 'srcset' ? value.split(',').map((part) => part.trim().split(/\s+/)[0]) : [value]
    for (const url of urls) if (isRemote(url)) found.push(url)
  }
  return found
}

/** The remote URLs a style sheet loads, `url(...)` and `@import`, in the order they appear. */
export function remoteReferencesInCss(css: string): readonly string[] {
  const found: { readonly at: number; readonly url: string }[] = []
  for (const match of css.matchAll(/url\(\s*([^)]*?)\s*\)/gi)) {
    if (isRemote(match[1])) found.push({ at: match.index, url: match[1].replace(/^['"]|['"]$/g, '') })
  }
  // an @import of a bare string ("@import 'x.css'"); @import url(...) was found above
  for (const match of css.matchAll(/@import\s+(['"])([^'"]+)\1/gi)) {
    if (isRemote(match[2])) found.push({ at: match.index, url: match[2] })
  }
  found.sort((a, b) => a.at - b.at)
  return [...new Set(found.map((f) => f.url))]
}
