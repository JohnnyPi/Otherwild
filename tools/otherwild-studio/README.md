# Otherwild Studio

> Reality is optional. Survival is not.

**Phase: VA.1-B, the application shell.** (VA.0's docs are in; VA.1-A's pinned scaffold passed on 29 Nov 2026.)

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
- **No project is open yet.** A labelled sample project comes in VA.1-C; real projects need the content repository (VA.2) and project safety (VA.5).
- **Local only:** system fonts, nothing fetched, no external links.

## Commands (from this folder)

```powershell
npm ci
npm run lint
npm run build
npm test
npm run dev        # http://127.0.0.1:5174
```

Node 22.14.0 and npm 11 (see `.nvmrc` and `package.json` engines). Dependencies are pinned exactly (`.npmrc` has `save-exact=true`), with `package-lock.json` committed.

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

VA.1 continues, step by step:
- **C:** tabs, navigation state and the labelled sample project;
- **D:** keyboard and focus, and proof that nothing is fetched;
- **E:** a browser smoke test and the build gate.

VA.2, the content repository, follows once VA.1's gate passes.
