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
- **Overriding:** a definition with another pack's full ID (`id: otherwild:vine-fiber`) replaces that pack's
  definition. The whole definition is replaced, so write every field, not just the ones you change; references inside
  it name other packs' IDs in full (`only: [otherwild:battery-d]`). You must depend on the pack you override. Listing
  the ID under `replaces:` in `pack.yaml` is optional.
- **Renaming:** to give a definition a new kebab-case ID, keep the old code with `catalog:` (`id: split-coconut`,
  `catalog: RCP-006`). The old ID, `my-mod:RCP-006`, then becomes an alias, so saves that use it can be brought up to
  date. Content must still use the new ID: an old ID in a reference is an error that names the new one. An alias
  can't be any definition's ID, and two definitions can't keep the same code (OW-CONTENT-025). An override keeps
  the alias of the definition it replaces.
- Several mods may override the same ID; the last one in the load order is used, and the report shows the chain
  (`otherwild → example-cordage → example-hardship`).

## When a mod is rejected

A mod is left out, whole, when:

- one of its files has an error (bad YAML, an unknown field, a reference to something no pack defines, an override
  of something that doesn't exist or of another kind);
- it depends on a pack that isn't installed, isn't enabled, is the wrong version, or was rejected itself;
- anything in it isn't ready to play: an item, recipe, resource source or device names a handler (`handler:` or
  `handlers:`) this build doesn't have, a misspelled one included, or a narrative entry is still `status: draft`;
- one of its items names an item handler but lacks what that handler needs (below);
- a loot row or room group names a facility kind or room the island doesn't have (`sites: [yrd]`, `room_names: ["Stor"]`).

Everything else still loads. If the default pack itself can't load, nothing does. A campaign remembers the packs it
started with (and their order); it only continues with the same packs loaded in the same order.

## What item handlers need

Every item handler (`handlers:` on an item) checks the item when it loads. An item that misses something is an error
naming the item, the handler and the field, and its mod is rejected. Every handler needs an item you can carry (not
`size: fixed`), and an item has at most one `use.*` handler, because only the first would ever run.

| Handler | Needs |
|---|---|
| `use.eat` | `food` |
| `use.drink`, `water.refill` | `fill` in `ml`, and the `potable` category |
| `use.read`, `map.park_map` | the `document` category |
| `use.stop_bleeding`, `use.clean_wounds`, `use.dress_wounds`, `use.adrenaline`, `treat.first_aid` | the `medical` category |
| `use.painkillers`, `use.antibiotics` | `fill` (the pills) and the `medical` category |
| `use.switch_light`, `light.flashlight` | the `light` category, and `holds` with `only` and `max_items` (battery slots) |
| `use.listen` | `holds` with `only` and `max_items` |
| `use.crack` | `light.glow_stick` too |
| `use.light_torch` | `light.torch` too |
| `light.flare`, `light.glow_stick` | the `light` category |
| `light.headlamp` | the `light` category, `wear: head`, and `use.switch_light` |
| `light.lantern` | the `light` category and `use.switch_light` |
| `light.torch` | the `light` category and `use.light_torch` |
| `fire.flame`, `fire.extinguish` | `fill` |
| `fuel.jerry_can` | `fill` in `L` |
| `key.keycard` | the `key` category |
| `wear.rain_cover` | `wear: body` |
| `use.bearing`, `use.treat_water`, `climb.rope`, `tool.pry`, `repair.tool_kit`, `repair.spare_parts` | nothing more |

## What mods can change today

Items, recipes, stations, resource sources, devices, narrative entries, and since M1a **what rooms hold**: room groups
and loot tables (the YAML kinds in the default pack). Where sources, benches and devices appear, the facility layouts
and the island's shape are still the engine's own tables; moving them into the pack, so a mod can change the island
too, is the next step (M1b onwards).

## Loot

The default pack's loot is in `content/packs/otherwild_default_pack/loot/` (seven tables) and its room names in
`room-groups/`. A row:

```yaml
- {rooms: [otherwild:workshops], room_names: ["Store"], sites: [yard], chance: 75, item: braided-rope, count: 2, inside: true}
```

| Field | Meaning |
|---|---|
| `rooms` | Room groups (`kind: room_group`); another pack's are named in full, `otherwild:workshops`. |
| `room_names` | Room names as the facility programmes give them; `Bunk room*` matches every name starting "Bunk room". At least one of `rooms` and `room_names`. A name no room has is an error. |
| `sites` | Facility kinds (`genetics`, `yard`, `docks`, `raptors`…, `paddock` for paddock viewing stations, and `transit` for lift and monorail stations); any facility if left out. A kind the island doesn't have is an error. |
| `chance` | Percent, 1 to 100, rolled for each matching room. |
| `item`, `count` | What, and how many (1 to 100). |
| `inside` | Into the room's last container (a desk, a locker), or on the floor if there's none. |
| `locked`, `level` | Lock the container placed, at level 0 to 3; `level` is also a keycard's level. |
| `condition`, `age_years` | Fix the item's condition (0 to 100) and age instead of what its facility's state would give. |

**Adding loot:** give your mod a `loot_table` of its own. Every loaded table is rolled: the packs' tables in load
order, each pack's by ID, rows in order, so your rows roll after the default pack's and every other item lands where
it did. **Changing loot:** override one of the default pack's tables by its full ID (`id: otherwild:loot-040-source-tools`)
and write the whole table. A room's rolls go by a row's place in that list, so an override with a different number of
rows moves the rolls of the tables after it: different items will turn up, but it's still the same for the same seed.

## The examples

| Folder | ID | What it shows |
|---|---|---|
| `example_cordage` | `example-cordage` | A new item and recipe (braided rope), a loot table that puts the rope in workshops, and an override of vine fiber. |
| `example_hardship` | `example-hardship` | Overrides the same vine fiber (so order decides) and the flashlight. |
| `example_broken` | `example-broken` | Rejected on purpose: its recipe makes an item no pack defines. |

From the command line, the same load the game does:

```powershell
dotnet run --project .\src\Otherwild.Runner -- content mods --enable otherwild,example-cordage,example-hardship,example-broken
```
