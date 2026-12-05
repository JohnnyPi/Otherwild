# Mods

A mod is a content pack: a folder with a `pack.yaml` and YAML definitions, exactly like the game's own pack in
`content/packs/otherwild_default_pack/`. The game finds mods in three places, in this order:

| Location | Where | Notes |
|---|---|---|
| built-in | `res://Content/packs` (the build's copy of `content/packs`) | The default pack, `otherwild`. Always loads: the game's code still names its IDs. |
| mods | `user://mods` (Windows: `%APPDATA%\Godot\app_userdata\Otherwild\mods`) | Put each mod in its own folder here. The menu's Mods screen has "Open mods folder". |
| repo-mods | this folder, `content/mods` | Only when the game runs from the Godot editor. Holds the examples. |

If two locations have a pack with the same ID, the first one found is used and the other is listed as unusable, so a
copy in `user://mods` wins over the one here.

## Load order

The Mods screen (front menu → Mods) lists every pack found. Tick a pack to load it; the arrows move it up or down. The
right-hand side shows what the order would load before anything changes: each pack's status, what it adds, what it
overrides and who overrides it, and why a mod is rejected. Apply saves `user://mods/load_order.yaml` and reloads the
content. Every load also writes its full report to `user://mods/load_report.txt` and to Godot's Output panel.

```yaml
schema: otherwild.load-order/v1
enabled:
  - "otherwild"
  - "example-cordage"
  - "example-hardship"
```

- Packs load top to bottom. **When two packs define the same ID, the later one wins.**
- A pack always loads after the packs it depends on, even if the list puts it earlier (the report says so).
- Packs that aren't listed are installed but off.

## Writing a mod

```yaml
# my_mod/pack.yaml
schema: otherwild.pack/v1
id: my-mod                 # lower case, letters, digits and '-', segments joined by '.'; also the namespace of its IDs
name: My mod
description: What it changes.
version: 0.1.0
requires_game: ">=0.1.0"
dependencies:
  - otherwild               # needed to use or override anything of the default pack's
content_roots: [items, recipes]
```

- **New content:** write IDs bare. `id: braided-rope` in pack `my-mod` is `my-mod:braided-rope`.
- **Using the default pack's content:** write the ID in full, `otherwild:multitool`, and list `otherwild` as a
  dependency. A bare `multitool` inside your pack means `my-mod:multitool`.
- **Overriding:** a definition with another pack's full ID (`id: otherwild:ITM-CRF-004`) replaces that pack's
  definition. The whole definition is replaced, so write every field, not just the ones you change; references inside
  it name other packs' IDs in full (`only: [otherwild:battery-d]`). You must depend on the pack you override. Listing
  the ID under `replaces:` in `pack.yaml` is optional.
- Several mods may override the same ID; the last one in the load order is used, and the report shows the chain
  (`otherwild → example-cordage → example-hardship`).

## When a mod is rejected

A mod is left out, whole, when:

- one of its files has an error (bad YAML, an unknown field, a reference to something no pack defines, an override
  of something that doesn't exist or of another kind);
- it depends on a pack that isn't installed, isn't enabled, is the wrong version, or was rejected itself;
- one of its items uses a mechanic (`handlers:`) this build doesn't have.

Everything else still loads. If the default pack itself can't load, nothing does. A campaign remembers the packs it
started with (and their order); it only continues with the same packs loaded in the same order.

## What mods can change today

Items, recipes, stations, resource sources, devices and narrative entries (the YAML kinds in the default pack). Where
items and sources appear on the island, the facility layouts and the island's shape are still the engine's own tables;
moving them into the pack, so a mod can change the island too, is the next step (M1 onwards).

## The examples

| Folder | ID | What it shows |
|---|---|---|
| `example_cordage` | `example-cordage` | A new item and recipe (braided rope), and an override of vine fiber. |
| `example_hardship` | `example-hardship` | Overrides the same vine fiber (so order decides) and the flashlight. |
| `example_broken` | `example-broken` | Rejected on purpose: its recipe makes an item no pack defines. |

From the command line, the same load the game does:

```powershell
dotnet run --project .\src\Otherwild.Runner -- content mods --enable otherwild,example-cordage,example-hardship,example-broken
```
