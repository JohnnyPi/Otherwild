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
- **Result:** **delivered, waiting for the user's run.**
