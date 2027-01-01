# Asset families: generator, output, gate, consumer

All paths are repo-relative. All generators live in `tools/ui-assets/`, all gates in `tools/ui-assets/tests/`.
"In build_all" means `tools/ui-assets/build_all.py` runs it (see its `UI_GENERATORS` and `ASSET_GENERATORS`).

## Table

| Kind | Generator (kit) | Writes | Gate | Runtime consumer | build_all |
|---|---|---|---|---|---|
| Ground flora (trees, saplings, bushes, grass, flowers, mushrooms) | `gen_ground_flora.py` (`groundkit`, `gen_props`, `gen_iso_nature`) | `dream/animations/ground/flora.json`, `flora/<stem>.glb` | `check_ground_flora.py` | `Dream.Rendering.Ground` (`GroundAssetSet`, `GroundScatterLayout`, `GroundScatterRenderer`) | yes |
| Ground stone (rocks, scree, pebbles, stumps, logs, roots, twigs, leaves, bones, dropped items) | `gen_ground_stone.py` (`groundkit`, `gen_props`) | `.../ground/stone.json`, `stone/<stem>.glb` | `check_ground_stone.py` | same | yes |
| Floor decals | `gen_ground_decals.py` (`groundkit`, own painters) | `.../ground/decals.json`, `decals/<stem>.glb` | `check_ground_decals.py` | same | yes |
| Ground drops (26 item-category models + `rarity_ring`) | `gen_drops.py` (`groundkit`, `gen_props`, `isoforge`) | `dream/animations/drops/<stem>.glb`, `drops.json` (`dream.drops/1`, not a ground family) | `check_drops.py` | `Dream.Rendering.Drops` (`GroundDropCatalog`, `GroundDropRenderer`) | yes |
| World props (hamlet, scenery) | `gen_props.py` (`charforge`, `gltfwrite`, `isoforge`) | `dream/animations/props/<name>.glb` | `check_props.py` | `dream/Rendering/Props/PropCatalog.cs`, `PropLayout.cs`, `PropRenderer.cs` | yes |
| Player | `gen_char_player.py` (`charforge`, `gltfwrite`) | `char/player_grim.glb` standalone; build_all writes `dream/animations/players/player-grim.glb` | `check_char.py` | `PlayerModelAssetDefinition` | yes |
| Villagers, hound | `gen_char_npc.py`, `gen_char_beast.py` | `dream/animations/npcs/villager-*.glb`, `dream/animations/enemies/hound.glb` | `check_actors.py` | `NpcVisualCatalog` in `dream/Rendering/Actors/NpcModelRenderer.cs` (`npc.vendor/smith/warden`) | yes |
| Risen skeleton (the first forged BIPED enemy) | `gen_char_skeleton.py` (`charforge`, `gltfwrite`, `isoforge`, `gen_char_player`) | `dream/animations/enemies/skeleton.glb` | `check_actors.py` | `SkeletonAssetDefinition`, `EnemyVisualCatalog` key `enemy.skeleton` | yes |
| Terrain tiles (one per `GeometryMaterialId` + grass top/side/bottom) | `gen_terrain.py` (`forge`) | `tools/ui-assets/terrain/<name>.png`, `terrain_manifest.json`, `terrain_sheet.png` | `check_terrain.py` | `StaticTerrainMaterialCatalog` reads `dream/animations/library/forge/<name>/<name>.albedo.png` (manual copy) | no |
| Item icons | `gen_items.py` (`forge`, `uiart`) | `dream/ui/items/` (`items.png`, `items.json`, `items_mask.png`, tier variants, ramps) | `check_items.py`, `check_loader.py` | `UiSpriteTable` page `items/items.json`; sprite name `item.<item key>` (`UiSpriteNames.Item`) | yes |
| HUD bar, orbs, plates | `gen_hud.py` (`forge`, `uiart`) | `dream/ui/hud/` | `check_hud.py`, `check_art.py --art`, `check_manifest.py` | `UiSpriteTable` | yes |
| Stone windows | `gen_window.py` | `dream/ui/window/` | `check_window.py`, `check_manifest.py` | `UiSpriteTable` | yes |
| Front-end menu | `gen_menu.py` (reuses `gen_window`) | `dream/ui/menu/` | `check_menu.py` | `UiSpriteTable`; `DREAM_MENU_CAPTURE=<dir>` walks the title screens | yes |
| Damage-number digits | `gen_fx.py` | `dream/ui/fx/` (`dmg_digits*.png/json`) | `check_fx.py` | `UiSpriteTable` | yes |
| Particles | `gen_particles.py` | `dream/ui/particles/particles.png`, `particles.json` (fixed 8x4 grid of 64 px cells, max 32 KB) | `check_particles.py` | `Dream.Rendering.Effects` (`FxInstance.RelativePath`) | yes |
| Iso sprites (legacy, sprite renderer) | `gen_iso.py` over `gen_iso_props/nature/relics.py` (`isoforge`) | `tools/ui-assets/iso/` only | `check_iso.py` | none in the perspective world; `gen_props` reuses their meshes | no |

## Worn and held items, sets and clips (ArtKit)

One module is one asset; a new file changes no list. `build_all.py` finds it by its place, writes only what belongs
to it and needs `--only` with its name to build nothing else.

| Family | Module | Writes | Checks |
|---|---|---|---|
| equipment | `tools/ui-assets/equipment/<visual id>.py` | `dream/animations/equipment/<visual id>.glb`, `.drop.glb`, `.json` | `tools/ui-assets/tests/equipment/` |
| clips | `tools/ui-assets/clips/human/<clip>.py` | `dream/animations/clips/human/<clip>.glb` | `tools/ui-assets/tests/clips/` |

### Adding an item

1. The item is a row in `dream/config/content/items.json` whose `visualId` begins with its slot's prefix
   (`held.weapon.`, `held.shield.`, `held.tool.`, `held.gear.` or `worn.<slot>.`); a model for an id that already
   has a row needs no edit there. A new row also needs its icon (see "Item icon" below).
2. Copy a module in `tools/ui-assets/equipment/` (`held.weapon.sword.py` for a held item,
   `worn.body.plate-cuirass.py` for a worn one) and keep the visual id as its name. It holds `FACTS` (slot, set,
   tier, hidden regions, grip, icon view, colours, texture size), `charts(density)` and `lay(mesh)`, and may
   have `paint(painter)`.
3. Build it: `python tools/ui-assets/build_all.py --only "<visual id>"`. That writes the model, the drop and the
   manifest. No C# changes: the item appears with its files.
4. Check it: `tools/dev/pygates.ps1 -Group art`.
5. Look at it: `python tools/ui-assets/pictures item <visual id>`, then in the game with the capture step
   `wear:<visual id>`.

### Adding a set

A set is its items: the same `set` name in each module's `FACTS`. The names are those of
`tools/ui-assets/contracts/item_manifest.json` (`leather`, `iron`, `plate`, `sorcerer`).

1. Put the shapes and paint the pieces share in a helper `_<set>.py` in `tools/ui-assets/equipment/`
   (`_plate.py` is the worked one). A file that begins with `_` is no asset.
2. Add each piece as under "Adding an item", each with the same `set`.
3. Look at them together: `python tools/ui-assets/pictures set <set>`, then in the game with
   `wear:set.<set>`.

### Adding a clip

1. Add `tools/ui-assets/clips/human/<clip>.py` with a function `clip()` that returns the ArtKit `ClipData`
   (`forward-walk.py` and `idle.py` are the worked ones). Its `meta` follows
   `tools/ui-assets/contracts/clip_format.json`: the foot contacts where a foot has to stay put, the speed of a
   gait, the strike moment of a swing, the marks of a skill.
2. Build it: `python tools/ui-assets/build_all.py --only "<clip>"`.
3. Check it: `tools/dev/pygates.ps1 -Group art`.
4. Look at it: `python tools/ui-assets/pictures strip clip <clip>` for the motion and
   `python tools/ui-assets/pictures strip transition <from> <to>` for the change from and to it.
5. If an action is to use it, name it in `dream/animations/actions.json`.

The table of fit poses, `tools/ui-assets/clips/_fit_poses.json`, is rebuilt once when clips are merged
(`build_all.py --tables fit_poses`), not with each clip.

The picture commands `set` and `strip` are those of `tools/ui-assets/contracts/picture_tool.md`; if the tool answers
that one "is not there yet", use `pictures item` and `pictures clip`.

## Per-family commands

Run from the repo root (see SKILL.md for the interpreter).

```text
python tools/ui-assets/gen_ground_flora.py  [out_root] [--only a,b] [--preview]
python tools/ui-assets/gen_ground_stone.py  [out_root] [--only a,b] [--preview]
python tools/ui-assets/gen_ground_decals.py [out_root] [--only a,b] [--preview]
python tools/ui-assets/gen_props.py         [out_dir]  [--only a,b]          # about 45 s
python tools/ui-assets/gen_terrain.py       [--only a,b] [out_root]          # --only must come first
python tools/ui-assets/gen_iso.py           [--only a,b DIR]
python tools/ui-assets/build_all.py         [ui_out_root]                    # everything in build_all

python tools/ui-assets/tests/check_ground_<family>.py [--fast] [--measure] [stem ...]
python tools/ui-assets/tests/check_props.py   [--fast] [--measure]           # about 90 s
python tools/ui-assets/tests/check_terrain.py [--fast] [--measure]
python tools/ui-assets/tests/check_iso.py     [--fast] [--partial] [--measure]
python tools/ui-assets/tests/check_art.py     [--fast] [--art --only bar,hp,mp,dragon]
python tools/ui-assets/tests/check_sources.py
```

`--preview` writes a review sheet to `tools/ui-assets/previews/ground_<family>.png`. For flora, `--preview` writes only
the sheet and does not run `main`. Sheets are review aids, not shipped assets.

Self-tests of the kits (run after editing a kit): `python tools/ui-assets/groundkit.py`, `gltfwrite.py`, `charforge.py`,
`enginelook.py`, `forge.py` (writes `previews/forge_sample.png`, gated by `check_art.py`).

## What a new asset touches, per family

- **Ground asset**: see `ground-assets.md`.
- **Prop**: a builder and a `PropSpec` entry in `gen_props.PROPS`; in `PropCatalog.cs` the `PropKind` enum,
  `KindCount`, `BoundsByKind`, `FileStems` and `Footprints` (check_props parses `FileStems` and `Footprints` from the
  C# with a regex, so keep the `new(<x>f, <z>f, <spread>)` shape); placement in `PropLayout.cs`.
- **Item icon**: an `icon_*` painter and an entry in `gen_items.ICONS` or `CATALOGUE_ICONS` (`(cols, rows, fn)`), keyed
  by the content key in `dream/config/content/items.json`; `(cols, rows)` must equal that item's `footprint`. Add the
  name to `EXPECTED` or `NEW_KINDS` in `check_items.py` under its footprint. `gen_items.py` may only import `numpy`,
  `PIL`, `uiart`, `forge` and `__future__ json math pathlib sys` (`check_items.THIRD_PARTY_OK | STDLIB_OK`).
- **HUD, window or menu sprite**: the sprite must also be listed in the Manifest tables of
  `docs/superpowers/specs/2026-11-01-classic-mmo-ui/07-asset-plan.md`; `check_manifest.py` parses those tables and fails
  on missing or extra sprites. Atlases are straight-alpha RGBA at 4 px per u, `yDown` true, rects exclude extrusion.
- **Terrain tile**: a `Tile` in `gen_terrain.TILES`; copy `tools/ui-assets/terrain/<name>.png` to
  `dream/animations/library/forge/<name>/<name>.albedo.png`. Retuning a tile shifts `gen_ground_decals.TILE_LUMA`,
  which `check_ground_decals.py` compares with the tiles on disk: update it and re-run the decal gate.
- **Actor**: rigid part hierarchy with the engine's node names, or a skin under the 32-joint cap; read the README
  section "charforge.py" and the specs it names before starting.

## Toolkit roles

- `uiart.py`: atlas packing, PNG I/O, `rng`, tokens, `shipped_errors`, `determinism_errors`. The only file allowed to
  read files freely.
- `forge.py`: the 2D lit-relief chain for UI art and terrain (`Relief -> bake -> age -> light -> finish -> downsample`).
- `isoforge.py`: `Mesh`, builders (`tube lathe grid box convex torus card`), `IsoMat`, `waves3`, the iso sprite renderer.
- `charforge.py`: rigs, clips, `unwrap_split`, `bake_albedo` (albedo only, no directional light), `GRIM_MATS`.
- `gltfwrite.py`: GLB writer (rigid or skinned), materials with `alpha_mode`, `alpha_cutoff`, `emissive_factor`,
  `double_sided`.
- `gen_props.py`: also the shared prop plumbing: `Part`, `M(token, ...)`, `WORLD_UNITS_PER_U`, `ALBEDO_LIFT`,
  `contact_texture`, `disc_arrays`, `DISC_LIFT`, `_weld`.
- `groundkit.py`: `GroundSpec`, budgets, `build_ground_asset`, `glb_bytes`, `manifest_entry`, `write_family`,
  `validate_manifest`, `glb_errors`, `family_errors`.
- `enginelook.py`: the engine's actor transfer function for gates (night constants, no tonemap). Not art.
