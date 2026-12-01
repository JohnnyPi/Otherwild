# Otherwild Studio — delivery ledger

## VA.0 / G0 — initial research and contract capture

- **Date:** 2026-11-24
- **Base:** `main` @ `59dbaa7bcdd3adbf781f338b65174cfc41f3575c`
- **Scope:** read-only GitHub rebaseline of relevant native content, legacy narrative, fixture and runner seams; design-contract review package.
- **Output:** `README.md`, `docs/baseline.md`, `docs/contracts.md`, `docs/progress.md`, and Windows baseline script.
- **Non-goals:** React scaffold, native code edits, new content kinds, renderer, graph engine, source migration, fixture-generator execution, and game-side mechanics.
- **Evidence:** GitHub connector read of `main` tree (627 entries, not truncated), core paths/algorithms and native test assertions; companion AB/UX/Plan source documents.
- **Native tests:** **not run** here — `dotnet` not installed in execution environment.
- **Frontend tests:** **not run** — app does not exist and npm registry inaccessible (`EAI_AGAIN`).
- **Result:** Documentation and targeted inventory produced; **G0 PENDING** local verification and review.
- **Risk:** GitHub connector could read `main` but branch creation returned `403 Resource not accessible by integration`; this handoff is provided as local, reviewable files, **not committed or merged**.

## Recommended local next steps

1. Create local branch from current `main` and apply the supplied new-files patch. Confirm the base SHA first; if `main` has moved, recheck changed native files.
2. Run `scripts/collect-baseline.ps1` in PowerShell (optionally `-IncludeIsland`) and keep the resulting report outside Git. Investigate unexpected failures without changing native code in the Studio branch.
3. Review engineering proposals in `docs/contracts.md` and distinguish accepted vs still open decisions.
4. Lock Node/npm/TS/React/Vite/lint/test tooling and license versions for the first app scaffold. Verify a non-watch test command and real install lockfile on the developer machine.
5. Start only **VA.1-A** after the G0 checklist is accepted: production scaffold and pinned toolchain, then **VA.1-B** shell, **C** tabs/fixture state, **D** keyboard/offline support, **E** browser smoke/build gate.

## VA.1 acceptance evidence to bank when completed

- `npm ci`, `npm run typecheck`, `npm run lint`, `npm run test`, `npm run build`, `npm run test:e2e` with exact counts and versions.
- Browser shell navigation, accessible landmarks, focus/selection return, compact mode, and synthetic fixture visibility.
- Blocked-external-network proof: app loads and functions while all non-local requests are denied.
- No changes to the C# simulation/native content schema or the legacy editor.

**Never report a task passed just because a source fixture specifies its expected result.**

## VA.1-A — scaffold and pinned toolchain

- **Base:** `feature/otherwild-studio` @ f6584c6.
- **Evidence (user's machine, 29 Nov 2026):** `npm ci` (244 packages, 0 vulnerabilities), `npm run lint` clean, and `npm run build` (vite 8.3.8, 20 modules). `npm test` ran vitest 4.1.12 with 2 files and **3/3** passing. Node 22.14.0.
- **Result:** the toolchain is installed and pinned. `App.tsx` was still Vite's starter page.

## VA.1-B — shell landmarks and responsive docks

- **Base:** `feature/otherwild-studio` @ e18c7db.
- **Scope:**
  - **The regions:** the shell (`src/app/Shell.tsx`), with top bar, workspace navigation, explorer, editor, inspector, problems and status line as labelled landmarks.
  - **The layouts:** wide, intermediate and compact (`src/app/layout.ts`; 1280 and 900 px, the UX bible's proposed values). Each layout's arrangement lives in a pure reducer (`src/app/shellState.ts`) and survives a resize across breakpoints.
  - **The workspace list:** `src/app/workspaces.ts`. Only Project opens; the rest are labelled with their plan phase and have no controls.
  - **The palette:** design tokens from UX §4.1 (`src/styles/tokens.css`), with selection, focus, warning and error as separate tokens.
  - **The starter page is gone:** Vite's starter assets and styles are removed, and the favicon replaced.
- **Non-goals:** tabs and the sample project (VA.1-C), keyboard shortcuts and the offline proof (VA.1-D), browser end-to-end tests (VA.1-E), resizable splitters and panel-size persistence (later in VA.1, or VA.3), and any content, graph or native bridge.
- **Tests:**
  - `src/test/layout.test.ts` (4) and `src/test/shellState.test.ts` (7). These were type-checked with TypeScript 7.0.2 and run against a stand-in for vitest where the work was written: **11/11**.
  - `src/test/shell.test.tsx` (7, jsdom): landmarks, planned workspaces without controls, panel toggles, problems collapse, the intermediate overlay with Escape and Pin, compact surfaces, and no external links.
  - **Expect 21 in all** (3 from VA.1-A plus 18 new).
- **Result:** **passed** on the user's machine (29 Nov 2026) and committed as 5dad870.

## VA.1-C — tabs, navigation state and the sample project

- **Base:** `feature/otherwild-studio` @ 7c98927 (after the rename to Otherwild).
- **Scope:**
  - **The sample project** (`src/project/sampleProject.ts`): a synthetic fixture with two packs, `fixture.sample` (five narrative documents and a dialogue) and `fixture.reference` (a read-only dependency with two items and a device). It holds identities, kinds and titles only: no prose, dialogue lines or canon. Its IDs follow the native rules (`IdRules.cs`). It's labelled **Fixture** in the top bar, the explorer, its overview and the status line; the save state reads "Fixture: nothing is saved".
  - **The project model** (`src/project/model.ts`, `subjects.ts`): packs and definitions summarised by identity, and subjects (the project, a pack or a definition) named by keys built from IDs, never from titles.
  - **Feature flags** (`src/app/features.ts`): `sampleProject`, on in this build. With it off, the landing page offers nothing.
  - **Navigation** (`src/app/navigation.ts`, pure): identity-keyed tabs; a click selects, a double-click or Open opens; Back and Forward restore tab, selection and scroll, reopening closed tabs and skipping subjects that have left the project. The history is capped at 50 places.
  - **The UI:** explorer tree (`Explorer.tsx`), inspector with Open (`Inspector.tsx`), tab bar with Back, Forward and the ARIA tabs keys (`EditorArea.tsx`), and read-only editors for the project, a pack and a definition, with breadcrumbs (`SubjectEditor.tsx`). Opening from a side panel brings the editor into view in the intermediate and compact layouts.
- **Non-goals:** arrow-key navigation in the explorer tree, focus return when a tab is closed with the mouse, global shortcuts, the error boundary and the offline proof (VA.1-D); Playwright tests (VA.1-E); keeping tabs over a reload (needs persistence, VA.5); per-workspace tab sets (with the second workspace); any editing, source or graph view (VA.2 onward).
- **Tests:**
  - **Pure:** `src/test/navigation.test.ts` (10), `src/test/sampleProject.test.ts` (4) and 2 more in `src/test/shellState.test.ts`.
  - **Component (jsdom):** 6 more in `src/test/shell.test.tsx`: the fixture labels, select versus open, close and Back, tab keys, breakpoints, and the flag turned off.
  - **Expect 43 in all** (21 before, plus 22 new).
- **Checked where the work was written:**
  - The pure tests ran against a stand-in for vitest: **28/28** (with the 4 layout tests and the infrastructure test).
  - The source was type-checked with TypeScript 6.0.3 against stand-in React types.
  - The app was bundled with React 19.2.8 (development build) and driven in Chromium through the same steps as the component tests, plus scroll restoration and the intermediate overlay: 8/8 scenarios, no console warnings and no requests outside the page.
  - Not run there: vitest itself, Testing Library, ESLint and the Vite build, which need the npm registry.
- **Result:** committed by the user as 2c19a0e (1 Dec 2026).

## VA.1-D — keyboard, focus, error boundaries and the offline proof

- **Base:** `feature/otherwild-studio` @ 737d1b5 (VA.1-C at 2c19a0e, then P4f).
- **Scope:**
  - **The explorer as a tree** (`src/app/tree.ts` pure, `Explorer.tsx`): the WAI-ARIA tree view pattern with a roving tab stop; ↑ ↓ Home End and type-ahead move, → ← expand, collapse and move in or up, Space selects, Enter opens. Moving never selects. The collapsed rows live in the shell's state (`setExpanded`), so they survive the explorer being hidden, and reset with each project. Each item is named by its own row (`aria-labelledby`), not its children's text.
  - **Focus return** (`src/app/focus.ts`): the shell dispatches with `flushSync`, then puts focus on the active tab if its control went away or was disabled: × and Delete, Back running out, opening from a panel over the editor or the compact explorer, opening and closing the project. A panel opened over the editor takes focus; Escape and Close give it back to its toggle. The shortcut list gives focus back to whatever had it.
  - **Scoped shortcuts** (`src/app/shortcuts.ts` pure): anywhere (Ctrl+S, F1, F6/Shift+F6), anywhere but a text field (Alt+←/→ Back and Forward), the editor only (Alt+↑, the level above). One window listener; controls that use a key themselves (the tree, the tabs, a panel's Escape) mark it handled first, and the tabs and the tree leave modified keys alone. F6 follows the UX bible's region order. **Shortcuts** in the top bar, or F1, lists them all.
  - **Error boundaries** (`ErrorBoundary.tsx`): around the app, the explorer, the editor and the inspector. A failing region shows what went wrong and Try again; a new subject or project retries it.
  - **The offline proof** (`src/offline/policy.ts`, `vite.config.ts`): the build writes a Content-Security-Policy (`'self'` only, images also as data URLs, no connections elsewhere) into the page, and fails if the emitted page or a style sheet refers to another host. Script text isn't searched (libraries carry harmless URLs in strings); the policy is what stops them. The dev server runs without it; `npm run preview` (port 4174) serves the build with it.
- **Non-goals:** Playwright tests and the build gate (VA.1-E); resizable splitters and panel-size persistence; global find (Ctrl+F stays the browser's until an editor has its own, VA.3); revealing a selection inside collapsed rows; a modal dialog (nothing needs one yet).
- **Tests:**
  - **Pure:** `src/test/tree.test.ts` (7), `src/test/shortcuts.test.ts` (7), `src/test/offline.test.ts` (6), and 2 more in `src/test/shellState.test.ts`.
  - **Component (jsdom):** `src/test/errorBoundary.test.tsx` (3), and 6 more in `src/test/shell.test.tsx`: the tree's keys, focus after × and Back, the overlay's focus in and out, F6, Ctrl+S with Alt+arrows and Alt+↑, and the shortcut list. The VA.1-C tests that clicked explorer buttons now use the tree's items.
  - **Expect 74 in all** (43 before, plus 31 new).
- **Checked where the work was written:**
  - The pure tests ran against a stand-in for vitest: **50/50**.
  - Both TypeScript projects (`tsconfig.app.json`, `tsconfig.node.json`) type-checked with TypeScript 6.0.3 against stand-in types for React, Testing Library, Vite and Vitest.
  - The app was bundled with React 19.2.8, development and production builds, served under the build's policy, and driven in Chromium with every non-local request blocked and recorded: 9/9 scenarios on each build (the six new component tests' flows, Enter from the compact explorer, Alt+← never leaving the page, and the error boundary on a harness page). No request was blocked because none was attempted, and there were no console warnings. A deliberate `fetch` and image to another host were refused by the policy (`connect-src`, `img-src`; Chromium failed the image with `csp`).
  - Not run there: vitest itself, Testing Library, ESLint and the Vite build, which need the npm registry.
- **Result:** **delivered, waiting for the user's run.**
