# Work log: Bolt and Mend skill icons

- Purpose: Bolt and Mend had no quickbar icon, so their tiles showed the letters "Bo" and "Me".
- Status: on `feat/skill-icons`, not merged.

## What landed

- `skill.bolt` (a barbed violet lance) and `skill.mend` (a stitched bone-green cross) are painted by `gen_hud.py` and
  packed on the hud sheet. No game code changed.
- The asset plan now also lists the shop, ember and Cleave sprites that already shipped, and the three hand counts of
  `check_manifest.py` follow it.
- `check_hud.py` has `check_skill_icons`: brightness, coverage and hue limits that keep Bolt, Mend and Cleave apart at
  tile size. A redrawn Cleave that looks like Bolt or Mend fails it.
- A skill whose `iconKey` has no sprite still shows two letters.

## Checked

- The rig's `setup`, `lint`, `build` and `test` gates, and the `hud` and `manifest` UI art checks.
- `check_char`, `check_menu` and `check_sources` are red, as they were before this change. The rig's gates do not run
  the UI art checks.
- Not in a running game. The golden scenes `spawn-noon`, `spawn-night` and `wolf-staged` change in quickbar slots 2
  and 3; their baselines still have to be looked at and recorded again.
