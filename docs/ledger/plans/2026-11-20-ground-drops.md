# Ground drops: generated models for every item, and no auto-pickup

Date: 2026-11-20. Base: master 4d404c81. Integration branch: `integrate/ground-drops`.

## Goal

Every ground item draws as an original generated model that suits it, with a tinted rarity ring, instead of the
0.3 m placeholder box. Rolled kill loot lands on the ground, claimed by the killer, and is collected only with E or by
clicking its label. Today `WorldSessionRuntime.GrantLoot` puts each drop straight into the killer's backpack
(`TryGrantRolled`) and only the overflow reaches the ground.

## Non-goals

- No protocol bump and no wire change: `ClientGroundItem` already carries `ItemKind`. Protocol stays at v23.
- Gold stays a direct credit (`GrantKillGold`): it is a wallet, not an item. Quest rewards, vendor, dev give and the
  starter kit are not drops and are unchanged.
- No per-item unique mesh where a category mesh plus a scale reads the same at the iso camera distance.
- The held/worn equipment path (`WeaponMeshCatalog`, `EquipmentShapeLibrary`) is unchanged.

## Decisions

- 25 category models + `sack` fallback + one shared `rarity_ring` = 27 GLBs, made by a new
  `tools/ui-assets/gen_drops.py` that reuses `groundkit.build_ground_asset` (`GroundSpec(cls="item", layer="cover",
  atlas=128)`), `glb_bytes`, `glb_errors`, and `gen_props`/`isoforge` helpers via `importlib`. It writes its own
  manifest, not `dream.ground/1`.
- Output: `dream/animations/drops/<stem>.glb` + `drops.json`. Not under `ground/`: `GroundAssetSet` loads every json
  there as scenery.
- Items lie flat (z-up authoring, 16 u = 1 m, 0.039 wu per u, player 1.2 wu tall). Long weapons ~0.70 wu, one-hand
  weapons/lantern/torch 0.45-0.55, shields/helm/chest/legs ~0.40, gloves/boots ~0.32, ring/amulet ~0.22 on a small dark
  cloth scrap. Height <= 0.22 wu except upright stems (lantern, potions, wisp_jar, helm, crown, boots) <= 0.30.
- Palette: blackened iron, old wood, umber leather, ash cloth, bone; potions dark wine / slate-blue glass. Every albedo
  channel <= 0.40. No emissive, no contact disc.
- Rarity ring: flat annulus ~0.45 wu outer radius, lifted 0.004 wu, opaque, neutral bone-grey, albedo_max <= 0.22.
  Drawn for every tier; Common untinted, Uncommon dim rose, Rare dim mint via the `"enemy"` program's
  `uActorTintOffset` (reset to zero after the pass).
- Notices keep `LootNotice(Name, Rarity, Lost, Gone)` byte for byte; `Lost` now means "went to the ground".
  `Lost && !Gone` -> "Dropped: X (Rare)"; `Lost && Gone` -> "X was lost"; gold -> "Looted: 12 gold"; a pickup pushes
  `Lost=false` -> "Looted: X (Rare)".
- E keeps preferring an NPC within 6 m over an item within 4 m (labels still reach the item).

## Shared contracts (frozen)

1. Stems, in `enum GroundDropModel` order; C# home `GroundDropCatalog.FileStems`, repeated in `gen_drops.STEMS` and
   pinned by a C# test:
   `blade, dagger, axe, mace, hammer, spear, bow, staff, lantern, torch, buckler, kite_shield, helm, crown, chest,
   gloves, boots, legs, cloak, wings, amulet, ring, wisp_jar, potion_heal, potion_mana, sack`.
   The ring is separate: `GroundDropCatalog.RingStem = "rarity_ring"`.
2. Manifest `dream/animations/drops/drops.json`: LF, `json.dumps(indent=2)` + newline, floats rounded to 3 decimals,
   entries in STEMS order with the ring last:
   `{"schema":"dream.drops/1","generator":"tools/ui-assets/gen_drops.py","meshes":[{"stem":"blade","file":"blade.glb",
   "radius":0.36,"height":0.05,"tris":412,"bytes":30111,"albedo_max":[0.31,0.29,0.27]}]}`.
   `radius` = max horizontal vertex distance (wu), `height` = max y (wu), `albedo_max` = per-channel max of encoded
   texel x baseColorFactor. GLB: one node named after the stem, material `ground.baked`, no skin/animation/BLEND.
3. `GroundDropCatalog`: `CullRadius = 0.7f`, `CullHeight = 0.45f`, `Radius(model)` pinned to the manifest within
   +/-0.02, `RingTintOffset(ItemRarity) -> Vector3`. Tests: radius x max item scale <= CullRadius, height x scale <=
   CullHeight, ring.albedo_max x (1 + offset) <= 0.40 per channel per rarity.
4. Item -> (model, scale), explicit table; a C# test requires every shipped key:

| Model | Items (scale) |
|---|---|
| blade | tool.field-blade 0.85, gear.iron-blade 0.95, gear.short-sword 0.9, gear.long-sword 1.0, gear.greatsword 1.3 |
| dagger | gear.iron-dagger 1.0 |
| axe | gear.hand-axe 0.85, gear.battle-axe 1.1 |
| mace | gear.flanged-mace 1.0 |
| hammer | tool.builder-hammer 0.85, tool.stone-maul 1.15, gear.war-hammer 1.1 |
| spear | gear.hunting-spear 1.0 |
| bow | gear.short-bow 0.85, gear.long-bow 1.0 |
| staff | gear.ash-staff 1.0, gear.bone-staff 1.0 |
| lantern | tool.survey-lantern 1.0, gear.ward-lantern 1.0 |
| torch | tool.torch 1.0 |
| buckler | gear.wooden-buckler 1.0 |
| kite_shield | gear.kite-shield 1.0, gear.tower-shield 1.2 |
| helm | gear.leather-cap 0.85, gear.iron-helm 1.0, gear.greathelm 1.1 |
| crown | gear.sorcerer-crown 1.0 |
| chest | gear.leather-vest 0.95, gear.chain-hauberk 1.0, gear.plate-cuirass 1.05, gear.sorcerer-regalia 1.05 |
| gloves | gear.iron-gauntlets 1.0, gear.leather-gloves 0.95, gear.plate-gauntlets 1.05, gear.sorcerer-gauntlets 1.0 |
| boots | gear.iron-boots 1.0, gear.leather-boots 0.95, gear.plate-sabatons 1.05, gear.sorcerer-sabatons 1.0 |
| legs | gear.plated-leggings 1.0, gear.leather-leggings 0.95, gear.chain-chausses 1.0, gear.plate-greaves 1.05, gear.sorcerer-greaves 1.0 |
| cloak | gear.travel-cloak, gear.hooded-cloak, gear.grave-mantle, gear.sorcerer-mantle (1.0) |
| wings | gear.gossamer-wings 1.0 |
| wisp_jar | gear.ember-wisp 1.0 |
| amulet | gear.ward-pendant, gear.bone-amulet, gear.iron-torc, gear.hollow-locket (1.0) |
| ring | gear.iron-band, gear.silver-ring, gear.bone-ring, gear.blood-ring (1.0) |
| potion_heal | consumable.weak-heal 0.85, consumable.minor-heal 0.9, potion.health 1.0, consumable.greater-heal 1.1 |
| potion_mana | consumable.minor-mana 0.9, potion.mana 1.0, consumable.greater-mana 1.1 |

   Runtime fallback for an unmapped key: by `VisualId` prefix (`worn.head.`->helm, `worn.body.`->chest,
   `worn.hands.`->gloves, `worn.feet.`->boots, `worn.legs.`->legs, `worn.neck.`->amulet, `worn.ring.`->ring,
   `worn.back.`->cloak, `held.shield.`->kite_shield, `held.weapon.`->blade, `consumable.potion.mana`->potion_mana,
   `consumable.`->potion_heal), else `sack`; log `[render-fault] drops unmapped <key>` once per key.
5. Server: no new wire fields. Kill drops are claimed for `GroundClaimTicks` (30 s) by the killer's character key and
   actor id, as overflow is today.

## Workstreams

- **A, assets (Python):** `tools/ui-assets/gen_drops.py`, `tests/check_drops.py`, `build_all.py`,
  `dream/animations/drops/**`, `previews/drops.png`, `.gitattributes`, `tools/ui-assets/README.md`, the
  generating-dream-assets skill tables. Gates: `check_drops.py` (full), `check_sources.py`, `groundkit.py`.
- **B, rendering (C#):** `dream/Rendering/Drops/GroundDropCatalog.cs`, `GroundDropLayout.cs`,
  `GroundDropRenderer.cs` (shaped like `PropRenderer`), `Rendering/Actors/WorldEntityRenderer.cs` (boxes removed,
  labels kept), `Rendering/Core/Render.GroundItems.cs`, tests under `dream.Tests/Rendering/Drops/`,
  `NpcModelRendererWiringTests.cs`, `GroundLabelTests.cs`, `docs/rendering-and-assets.md`. Tiers: Rendering, Client.
  Manifest-pin tests are red on B alone and green after A is merged.
- **C, no auto-pickup (server, HUD, dev):** `WorldSessionRuntime.Loot/Ground/DevCommands/Persistence.cs`,
  `PlayerInventoryService.Ground.cs`, `InventoryPushMessage.cs` (comment), `LootFeedbackSystem.cs`,
  `PlayScene.Economy.cs` (0.5 s pickup-intent de-dup), `Server/DevCommands.cs`,
  `DedicatedServerHost.DevCommands.cs`, `docs/configuration.md`, `docs/architecture.md`, and the loot tests that
  encode direct grant (LootGrantTests, WaveIAdversarial*, ClassicHudIteration2RuntimeAdversarialTests,
  LootPushLoopbackTests, EnemyLootEndToEndTests, GroundItemsLoopbackTests, M3EndToEndLoopbackTests,
  LootFeedbackSystemTests). Adds `/dev drop <item|all> [rarity] [count]`, `TryDropFixed` for items without rolls,
  `TryGetGroundItem`, a pickup notice, and `RebindGroundClaims` on rejoin. Drops snap to `TryFindStandable` within
  1.5 m of the death height. Tiers: Simulation, Net, Client.

Merge order: A -> B -> C. Then the full suite once, a whole-diff review split by domain, captures (noon and night with
`dev:drop:all`, a rare close-up, and a pickup with `keys:e`), and `tools/golden/run.ps1 -Scene all -FromSource`.
