# 2026-11-21: ground drops (generated models for every item, no auto-pickup)

Plan: `docs/ledger/plans/2026-11-20-ground-drops.md`. Branch `integrate/ground-drops` from `master` `4d404c81`; not
merged, not pushed.

## Why items were white boxes

`WorldEntityRenderer` drew every ground item as a 0.3 m untextured cube: no ground model existed for any item, and
nothing mapped an item kind to one. Separately, `WorldSessionRuntime.GrantLoot` put rolled kill loot straight into the
killer's backpack (`TryGrantRolled`), so only overflow ever reached the ground.

## What was built

- Assets: `tools/ui-assets/gen_drops.py` (on `groundkit.build_ground_asset`), 25 category models + `sack` fallback +
  one shared `rarity_ring` = 27 GLBs in `dream/animations/drops/` with a `dream.drops/1` manifest (749,856 bytes,
  <= 666 tris per mesh, every albedo channel <= 0.40). Gate `tests/check_drops.py`, preview `previews/drops.png`.
- Rendering: `Rendering/Drops/GroundDropCatalog` (explicit table for all 65 droppable items -> model + scale,
  VisualId-prefix fallback, then `sack` with a one-time `[render-fault]` log), `GroundDropLayout` (allocation-free sort
  by model, ring lift), `GroundDropRenderer` (PropRenderer-shaped, shadow casters, rarity ring tinted through
  `uActorTintOffset`). The boxes are gone; labels stay.
- Server: kill loot always goes to the ground, claimed for 30 s by the killer's character key. Pickup only with E in
  4 m or a label click; a full bag says so and leaves the item. Drops spread on a 0.7 m golden-angle ring, snapped to
  standable ground within 1.5 m of the death height, stepping in toward the death point, then straight down onto the
  first solid cell under it. Claims detach on leave and rebind on rejoin. A per-frame client pickup de-dup stops E plus a
  label click sending two intents. `/dev drop <item|all> [rarity] [count]`. No protocol bump (still v23).
- HUD: "Dropped: X (Rare)", "Looted: X (Rare)" on pickup, "X was lost" when a drop could not land.

## Verification

- Full suite on 4d08f8d2: 10918/3; the 3 were fix loop 2's test-side snap helpers. Fix round 3 corrected them, added
  the straight-down fallback and an airborne-reference test, and a direct restore-delta test; targeted 186/0.
  Full suite after round 3: 10922 passed, 0 failed, 47 skipped (268.6 s).
- Captures (`artifacts/captures/drops-*`): every model with its ring at noon (`dev:drop:all`), night (items outside
  torchlight are dark like the rest of the world), an item lying 600+ frames next to the player, a label-click pickup
  ("Looted: Long Sword (Rare)", item in the bag), and a real wolf kill dropping a draught on the ground.
- Golden: every snap frame passes; each scene's `01-play.png` fails identically on a master-based branch (stale
  baseline, not this change).
- Reviews: three whole-diff reviews split by domain; every must-fix addressed.

## Not verified / open

- No golden scene shows ground drops yet.
- The capture harness `keys:` step cannot press E, so the E path is covered by loopback tests only, not a capture.
