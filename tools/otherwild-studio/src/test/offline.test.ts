import { describe, expect, it } from 'vitest'
import indexHtml from '../../index.html?raw'
import shellCss from '../styles/shell.css?raw'
import tokensCss from '../styles/tokens.css?raw'
import {
  CONTENT_SECURITY_POLICY,
  isRemote,
  POLICY_DIRECTIVES,
  remoteReferencesInCss,
  remoteReferencesInHtml,
  withPolicy,
} from '../offline/policy'

describe('the offline policy', () => {
  it('allows only the page’s own origin (and data URLs for images), and connects nowhere else', () => {
    for (const directive of POLICY_DIRECTIVES) {
      const sources = directive.split(/\s+/).slice(1)
      for (const source of sources) expect(["'self'", "'none'", 'data:']).toContain(source)
    }
    expect(CONTENT_SECURITY_POLICY).toContain("connect-src 'self'")
    expect(CONTENT_SECURITY_POLICY).toContain("default-src 'self'")
  })

  it('goes first in the page’s head, once', () => {
    const page = withPolicy('<!doctype html><html><head><title>x</title></head><body></body></html>')
    expect(page).toMatch(/<head>\s*<meta http-equiv="Content-Security-Policy" content="default-src 'self';/)
    expect(withPolicy(page)).toBe(page)
    expect(() => withPolicy('<body></body>')).toThrow(/no <head>/)
  })

  it('tells remote URLs from local ones', () => {
    for (const url of [
      'https://cdn.example/x.js',
      'http://example.com',
      '//fonts.example/a.css',
      'ws://h:1',
      ' "https://x" ',
    ]) {
      expect(isRemote(url)).toBe(true)
    }
    for (const url of ['/assets/index.js', './a.css', 'favicon.svg', 'data:image/svg+xml,<svg/>', 'blob:abc', '#top']) {
      expect(isRemote(url)).toBe(false)
    }
  })

  it('finds remote scripts, links and images in a page', () => {
    const page = `<link rel="stylesheet" href="https://cdn.example/a.css"><script src='//cdn.example/b.js'></script>
      <img srcset="/a.png 1x, https://img.example/b.png 2x" src=/local.png><a href="#here">here</a>`
    expect(remoteReferencesInHtml(page)).toEqual([
      'https://cdn.example/a.css',
      '//cdn.example/b.js',
      'https://img.example/b.png',
    ])
  })

  it('finds remote url() and @import in a style sheet', () => {
    const css = `@import "https://fonts.example/a.css"; @import url(//b.example/c.css);
      .a { background: url('https://img.example/x.png') } .b { background: url(/local.svg) } .c { mask: url(data:x) }`
    expect(remoteReferencesInCss(css)).toEqual([
      'https://fonts.example/a.css',
      '//b.example/c.css',
      'https://img.example/x.png',
    ])
  })

  it('finds nothing remote in the Studio’s own page and style sheets', () => {
    expect(remoteReferencesInHtml(indexHtml)).toEqual([])
    expect(remoteReferencesInCss(shellCss)).toEqual([])
    expect(remoteReferencesInCss(tokensCss)).toEqual([])
  })
})
