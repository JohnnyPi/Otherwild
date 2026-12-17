# Content

The game's authored content, as YAML packs that `src/Otherwild.Content` loads (P1). Reference:
`claude/p1a-content-library.md` in the project; contracts: `claude/contracts.md`.

- `packs/otherwild_default_pack/` is the game's own pack. Its IDs are the `otherwild` namespace.
- `mods/` holds example mods (M0): `example_cordage` and `example_hardship` both override the same item, and
  `example_broken` is rejected on purpose. See `mods/README.md` for how mods, load order and overrides work.
- `tooling/crosswalk.csv` is the offline record of catalog IDs that became existing `otherwild:` kinds (contracts §1),
  and of the 55 renamed to kebab-case in step 2.5 (each keeps its code in `catalog:`):
  `old,new,reason`. Nothing reads it at run time. The tests check it against the definitions' `source_ids` and `catalog`.

Check the packs:

```powershell
dotnet run --project .\src\Otherwild.Runner -- content validate            # finds content/packs
dotnet run --project .\src\Otherwild.Runner -- content validate --runtime  # fails until P5's handlers exist
```

The Godot project's build copies `packs/` to `godot/Content/packs/` (git-ignored), and the game loads that copy
through `res://`. Run from the editor, the game also loads this folder and checks the fingerprint is the same;
the front menu shows the result. An export preset must list `*.yaml` under "Filters to export non-resource files".
Narrative entries can be written with the Narrative Studio (`tools/narrative-studio/`).

Check a mod set the way the game loads it (M0):

```powershell
dotnet run --project .\src\Otherwild.Runner -- content mods                                   # the default pack only
dotnet run --project .\src\Otherwild.Runner -- content mods --enable otherwild,example-cordage,example-hardship,example-broken
dotnet run --project .\src\Otherwild.Runner -- content mods --mods <folder> --order <folder>\load_order.yaml
```
