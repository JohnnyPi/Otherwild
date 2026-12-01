# Otherwild Studio

> Reality is optional. Survival is not.

**Phase: VA.1-E, browser tests and the build gate; this closes VA.1.** (VA.0's docs are in; VA.1-A's pinned scaffold and VA.1-B's shell passed on 29 Nov 2026; VA.1-C, tabs and the sample project, and VA.1-D, keyboard, focus, error boundaries and the offline proof, were committed on 1 Dec.)

Otherwild Studio is the offline-first React/TypeScript/Vite authoring application for *Otherwild: The Impossible Eden*. It lives at `tools/otherwild-studio/`, alongside the existing `tools/narrative-studio/`, which stays in use until the Studio reaches parity (G3).

## What runs today

The application shell (UX §3):

- **Regions:** a top bar, workspace navigation, an explorer, the editor, an inspector, a collapsible problems panel and a status line, each a labelled landmark.
- **Three layouts by width:**
  - **wide (1280 px and up):** all three columns docked;
  - **intermediate (900–1279 px):** a side panel opens over the editor, Escape closes it, and one panel can be pinned;
  - **compact (below 900 px):** one surface at a time, switched between Explorer, Editor and Inspector.
- **Each layout keeps its own arrangement,** so resizing across a breakpoint and back loses nothing.
- **Workspaces:** only **Project** can be opened. The other ten are listed under *Planned* with the phase that brings each one, and have no controls.
- **The sample project (fixture mode):** *Open the sample project* loads a small project built into the Studio: two packs (`fixture.sample`, and `fixture.reference` as a read-only dependency) and nine definitions, with identities and titles only, no prose. It is labelled **Fixture** in the top bar, the explorer, its overview and the status line. Nothing in it is read from or saved to your files. It's behind the `sampleProject` feature flag (`src/app/features.ts`).
- **Selecting and opening:** a click selects (the inspector shows the subject's identity); a double-click, or **Open** in the inspector, opens it in a tab. Selecting is never a navigation.
- **Tabs:** keyed by identity, so opening an open subject focuses its tab, and titles come from the subject. Closing a tab never touches the project. The arrow keys, Home and End move between tabs, and Delete closes the focused one.
- **Back and Forward:** opening, switching tabs and closing the active tab are navigations. Back and Forward put back the tab, its selection and its scroll position, reopening a closed tab if need be.
- **The explorer is a tree** (WAI-ARIA tree view): one row is in the tab order; ↑ ↓ Home End and a first letter move between rows, → and ← expand and collapse, Space selects and Enter opens. With the mouse, ▸/▾ expands and collapses. Focus (a blue ring) and selection (a green fill) always look different, and collapsed rows survive the explorer being hidden.
- **Focus is never lost:** closing a tab (× or Delete), running out of Back, opening something from a panel over the editor or from the compact explorer, and opening or closing the project all leave focus on the active tab. A panel opened over the editor takes focus, and Escape or Close gives it back to its toggle in the top bar.
- **Shortcuts, by scope** (`src/app/shortcuts.ts`; **Shortcuts** in the top bar or F1 lists them):

  | Keys | Where | What it does |
  |---|---|---|
  | Ctrl+S | anywhere | says what was saved (with the sample project: nothing, it's a fixture) instead of the browser's Save page |
  | F1 | anywhere | shows or hides the shortcut list |
  | F6 / Shift+F6 | anywhere | moves to the next or previous region: top bar, workspaces, explorer, tabs, editor, inspector, problems |
  | Alt+← / Alt+→ | anywhere but a text field | Back / Forward (the browser's own Back never leaves the Studio) |
  | Alt+↑ | the editor | opens the level above, as the breadcrumbs do |

  On a Mac, ⌘ works for Ctrl and Option for Alt. Keys the browser keeps (Ctrl+W, Ctrl+T, Ctrl+Tab) aren't used, and Ctrl+F stays the browser's find until an editor has its own.
- **Error boundaries:** the explorer, the editor and the inspector each have one, and so does the whole app. A region that fails to draw says so with **Try again**, the rest keeps working, and moving to another subject retries it.
- **Tested in a real browser:** Playwright drives Chromium against the **built** Studio (`npm run test:e2e`, `tests/e2e/`): the shell and its three layouts as the window really resizes, the sample project's tabs, selection, Back and scroll, every keyboard flow above, and the offline proof. Every test runs with all non-local requests refused, and fails if the Studio tried to make one or logged a warning or an error.
- **Real projects** need the content repository (VA.2) and project safety (VA.5).
- **Local only, and proven:** system fonts, nothing fetched, no external links. The build writes a Content-Security-Policy into the page that lets it load only from where it was served and connect nowhere else, and the build fails if the page or a style sheet points at another host (`src/offline/policy.ts`). The dev server runs without the policy (React's fast refresh needs an inline script); `npm run preview` serves the build with it.

## Commands (from this folder)

```powershell
npm ci
npm run test:e2e:install   # once per machine: Playwright's Chromium (the only download, never at test time)

npm run typecheck          # tsc -b: the app, the build config and the browser tests
npm run lint
npm test                   # vitest: the pure and component tests
npm run build
npm run test:e2e           # builds, serves the build on 127.0.0.1:4174, and runs the browser tests
npm run gate               # all of the above in order (typecheck, lint, test, then test:e2e, which builds)

npm run dev                # http://127.0.0.1:5174
npm run preview            # the built Studio with its offline policy, after npm run build: http://127.0.0.1:4174
```

`npm run gate` is the build gate: it stops at the first failure. `npm run test:e2e` needs port 4174 free (close a running `npm run preview` first). A failed browser test keeps a trace in `test-results/`; open it with `npx playwright show-trace <path>`, or see `playwright-report/` (`npx playwright show-report`). Neither folder is committed.

Node 22.14.0 and npm 11 (see `.nvmrc` and `package.json` engines). Dependencies are pinned exactly (`.npmrc` has `save-exact=true`), with `package-lock.json` committed. Playwright is 1.63.0; its Chromium is installed outside the repo (`%LOCALAPPDATA%\ms-playwright` on Windows).

## Start here

- [`docs/baseline.md`](docs/baseline.md): the observed source inventory, CLI contracts, environment limits and baseline commands.
- [`docs/contracts.md`](docs/contracts.md): authority boundaries, the first supported adapter, identity, content and graph rules, and proposed decisions for review.
- [`docs/progress.md`](docs/progress.md): the delivery ledger.
- [`scripts/collect-baseline.ps1`](scripts/collect-baseline.ps1): an optional collection of local build, test and content-validation results. It doesn't rewrite fixture packs.

## Source authority

The three companion documents, in the project:

1. `Otherwild_Studio_Architecture_Bible_v1_0.md`: identity, semantic graphs, edit and storage boundaries.
2. `Otherwild_Studio_UX_Design_Bible_v1_0.md`: layout, navigation, accessibility and the authoring experience.
3. `Otherwild_Studio_Implementation_Plan_v1_0.md`: the VA.0–VA.15 dependencies and gates.

The native `Otherwild.Content` code remains the authority for pack parsing, IDs, schema validation, handler declarations and fingerprints. The Studio is **not** allowed to invent executable native kinds, effects or save formats.

## Technical branding rule

Otherwild is the product name everywhere since the rename of 29 Nov 2026: the repo (`JohnnyPi/Otherwild`), the `Otherwild.*` C# projects and namespaces, the formats (`otherwild.pack/v1`, `otherwild.content/v1`), maps (`.owmap`) and scripts (`.ows`). The base game's pack is `content/packs/otherwild_default_pack/`, with pack ID and namespace `otherwild`. `Otherwild Script` and `.ows` are not supported runtime formats yet.

## Next

VA.1 is complete once `npm run gate` passes on a developer machine (G1). **VA.2, the content repository,** follows: reading real packs through the native rules, read-only first.
