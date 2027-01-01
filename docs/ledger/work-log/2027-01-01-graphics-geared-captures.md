# Geared captures: capture steps, crowd, golden scenes, skills and documents

## What changed

- The capture script takes three steps that change only what this client draws: `wear:` (gear, sets and lists of
  items), `act:` (a held moment of an action) and `crowd:` (up to eight geared players walking a circle around the
  player, for frame rate measurements). The crowd carries the names `Crowd 1` to `Crowd 8` on the player list and the
  name plates.
- `capture.ps1` prints the lines of the `wear:`, `act:` and `crowd:` steps under `--- gear steps ---` and ends with
  exit code 4 when one of them failed, also with `-AllowDevErrors`; 1 and 3 come first. The choice is in
  `skills/capturing-dream-screenshots/scripts/gear-steps.ps1`, which is tested without starting the game.
- Four golden scenes: `gear-rest-day`, `gear-rest-night`, `gear-motion-day`, `gear-motion-night`. None has a
  baseline.
- The asset, capture, creature and combat skills, `tools/ui-assets/README.md`, `tools/golden/README.md` and
  `docs/handoff/graphics-stack-brief.md` describe equipment and clips as ArtKit modules and the renderer with its
  HDR target, tone shoulder, specular light, moon shadows and zoom.

- `docs/rendering-and-assets.md`, `docs/configuration.md` and `AGENTS.md` describe the steps, exit code 4, the new
  player figure and the recipes. `.gitattributes` keeps item manifests and art contracts LF.

Landed tests changed on purpose: the five "not there yet" rows of `HudCaptureWearStepTests`, which the steps now
accept or refuse with a reason. No other landed test changed.

## Adding an item

1. A row in `dream/config/content/items.json` whose `visualId` begins with its slot's prefix (`held.weapon.`,
   `held.shield.`, `held.tool.`, `held.gear.`, `worn.<slot>.`), with its icon.
2. Copy a module in `tools/ui-assets/equipment/` and keep the visual id as its name.
3. `python tools/ui-assets/build_all.py --only "<visual id>"`; no C# changes.
4. `tools/dev/pygates.ps1 -Group art`, then `python tools/ui-assets/pictures item <visual id>` and
   `wear:<visual id>` in a capture.

## Adding a set

1. Shared shapes in `_<set>.py` in `tools/ui-assets/equipment/`.
2. Each piece as an item, with the same `set` in its module.
3. `python tools/ui-assets/pictures set <set>`, then `wear:set.<set>` in a capture.

## Adding a clip

1. A module `<clip>.py` with `clip()` in `tools/ui-assets/clips/human/`: contacts, speed or strike moment, marks.
2. `python tools/ui-assets/build_all.py --only "<clip>"`, then `tools/dev/pygates.ps1 -Group art`.
3. `python tools/ui-assets/pictures strip clip <clip>` and `strip transition <from> <to>`.
4. Name it in `dream/animations/actions.json` if an action uses it.

The full recipes are in `skills/generating-dream-assets/references/asset-families.md`.

## Picture commands in the texts

Compared with the tool on this branch: `pictures item` and `pictures clip` run. `set`, `strip`, `compare`, `enemy`,
`villager` and `drop` answer "is not there yet"; the texts name `set`, `strip clip` and `strip transition` as
`tools/ui-assets/contracts/picture_tool.md` defines them.

## Acceptance ids

| Ids | Base `805b85ec` | Head |
| --- | --- | --- |
| R074, R247 to R254 | not run | green (23 C# tests) |
| R201, R226 to R236 | 12 of the file's 19 tests red | green (19 of 19) |
| R267 | its test file red | green (3 of 3) |
| R204 | red | red |

R204 stays red for the same reason at both: `skills/creature-asset-generator/designs/hare.py` writes `GreyHare.glb`,
which git does not track. R205, in the same test file, is red at both too (no quick gate reads
`skeleton_warrior.glb`).

## Verification

On the joined code: `dream-gate setup`, `lint` and `build` pass; `dream-gate test` passes with 37 Python gates and 286
C# tests. The first run ended because `art-equipment-shipped_items` passed its 300 s limit on a busy machine; run
alone it took 137 s. The full suite was not run here.

## Commands to run in the game

All of them open the game's window. Build the capture exe first (capture skill).

```powershell
$cap = '.\skills\capturing-dream-screenshots\scripts\capture.ps1'
$gear = 'play,keys:g:3,wear:set.plate+held.weapon.sword+held.shield.kite'
powershell -ExecutionPolicy Bypass -File $cap -Name gear-stand  -Env 'DREAM_NEW_FIGURE=1,DREAM_MAX_FPS=60' -Script "$gear,act:stand,wait:60,snap"
powershell -ExecutionPolicy Bypass -File $cap -Name gear-walk   -Env 'DREAM_NEW_FIGURE=1,DREAM_MAX_FPS=60' -Script "$gear,act:walk,wait:60,snap"
powershell -ExecutionPolicy Bypass -File $cap -Name gear-attack -Env 'DREAM_NEW_FIGURE=1,DREAM_MAX_FPS=60' -Script "$gear,act:attack,wait:60,snap"
```

Frame rate with eight geared players and twenty enemies at 1440 x 1024:

```powershell
powershell -ExecutionPolicy Bypass -File $cap -Name crowd-fps -Env 'DREAM_NEW_FIGURE=1,DREAM_RENDER_PERF_LOG=1,DREAM_MAX_FPS=0,DREAM_VSYNC=off' -Script 'play,keys:g:3,size:1440:1024,dev:clear;boost;spawn:wolf:16:8;spawn:wolf:4:5,crowd:8,wait:2000,wait:2000,snap'
Select-String artifacts\captures\crowd-fps\out.log -Pattern '^\[render-perf\] frame='
```

The two `spawned <n> Wolf` replies must add up to 20: a place without standable ground is left out without an error.
Ignore the first `[render-perf]` lines, while models load. 144 frames a second are 6.94 ms a frame.

Record the golden scenes only after held moments are played and the plate set has its models:

```powershell
powershell -ExecutionPolicy Bypass -File tools\golden\run.ps1 -Scene gear-rest-day -Record -Runs 10
powershell -ExecutionPolicy Bypass -File tools\golden\run.ps1 -Scene gear-rest-night -Record -Runs 10
powershell -ExecutionPolicy Bypass -File tools\golden\run.ps1 -Scene gear-motion-day -Record -Runs 10
powershell -ExecutionPolicy Bypass -File tools\golden\run.ps1 -Scene gear-motion-night -Record -Runs 10
```

## Unverified

- No look has been seen in the game and no frame rate measured. `capture.ps1` and the four scenes were not run.
- Until the figure plays held moments, `act:` changes the state and the log, not the picture.
