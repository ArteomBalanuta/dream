# Work log: graphics overhaul, contracts and acceptance harness

- Purpose: fix every shared format and interface of the new characters, equipment and movement before they
  are built, and give requirements a test runner.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: none. The old figure stays the default, the new types are empty or unread, and no
  picture or sound changes. No window was opened and nothing was judged by eye.

## What exists now

- **Data:** `tools/ui-assets/contracts/` holds `human_rig.json` (58 joints), `body_form.json` (generated from
  the body field by `figure/form.py`), `actor_asset.json`, `clip_format.json`, `item_manifest.json` and
  `picture_tool.md`; `dream/animations/actions.json` holds the action table.
- **Python signatures:** `artkit.py`, `clip_player.py` and `actor_look.py` raise `NotImplementedError` with
  their own name until the implementation exists.
- **C#:** `dream/Rendering/Contracts/` (joints, poses, gear preview, catalogue, draw facts). `ActorMotionSystem`,
  `EquipmentCatalog` and `FigureRenderer` are shells; `PlayScene` calls the two motion hooks.
  `DREAM_NEW_FIGURE=1|0` is read at start and changes nothing yet.
- **Gates:** art checks are found by place and mark; `check_sources.py` holds two import rules with 20 outside
  names (`tools/dev/README.md`).
- **Acceptance:** `tools/dev/acceptance.ps1 <ids>` (`tools/dev/README.md`).

## Measured numbers

**Body form.** Largest distance between the rings and the field, in model units (1.408 a metre), by the
sampling of `check_body_form.py`:

| Part or place | Limit | Measured |
| --- | --- | --- |
| torso | .004 | .0039 |
| torso, two named places | .0045 | .0042, .0040 |
| neck, head | .004 | .0037, .0034 |
| shoulder, upper arm, forearm, hand | .004 | .0031, .0033, .0025, .0037 |
| thigh, shin, foot | .004 | .0035, .0034, .0032 |
| armpit, crotch | .010 | .0079, .0080 |
| neck, lower and upper | .010 | .0039, .0050 |
| nose, ears | .012 | .0043, .0052 |
| thumb, finger ridges | .012 | .0111, .0089 |

A finer, offset sampling run once by hand found the torso at .0043 (13 points over .004) and one foot point at
.0041, both within the .0005 accepted for it.

**For later work.** Several parts are within .0005 of their limit, so a check of the real mesh has little room.
Gloves, gauntlets and open helms are checked against the real mesh at the named places, not against the body
form. One stack of rings cannot hold a hole, so the closed fist's grip channel (radius .026) opens towards the
body.

**Wolf gait speeds** in `clip_format.json`, measured on its paws (median backward speed while planted within 4%
of its height): walk .52, gallop 1.52. The joint ranges the designs do not state are the largest turns of the
motion prototype, rounded up to 5.

**Gate time:** `pygates.ps1 -Group art -Throttle 4` ran 4 checks in 22 s; the body form check alone took 15 s.

## Left open

- The rules of `check_sources.py` read the source text, so a name reached by `getattr` is not seen.
- `tools/dev/test.ps1` looks for `testhost` processes only, so it does not see a suite that was built without
  the `OS` environment variable and runs under `dotnet`. `acceptance.ps1` does.
- The body's look has not been judged; the field is held to numbers only.
