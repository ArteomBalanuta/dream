# Work log: world look acceptance tests

- Purpose: the slices that build the world look need a bar that exists before them, one test per requirement.
- Status: on `test/world-look-acceptance`, not merged.

## What landed

- 143 test classes in `dream.Tests/Acceptance/WorldLook`, one per requirement. Each is skipped unless
  `DREAM_ACCEPTANCE=1`, so a red one does not fail a gate. The game does not change.
- One copy of the test helpers (`Stage`, `Late`, `HudReader`), and `WorldLookRosterTests`, which is not skipped and
  fails when a class is lost, named wrongly or outside the render collection.

## At the base `7257adee`

One run of the whole folder with `DREAM_ACCEPTANCE=1`: 213 tests, 115 failed and 98 passed, in 8 min 23 s. A
requirement is red when at least one of its tests fails; each failure message starts with its id. 107 are red and 36
green. The game code of the run is that of the base. One test was added after that run, for how R094 reads a letter's ink;
it passes.

- Red: R007-R017, R023, R026-R040, R046, R048-R050, R053-R060, R063-R085, R087-R097, R101-R121, R124-R128, R130,
  R140, R147, R149-R153.
- Green: R003, R004, R018-R022, R024, R025, R041-R045, R047, R051, R052, R061, R086, R098-R100, R122, R123, R129,
  R131-R139, R141, R148. Each of these holds a made-up bad example that its measure refuses.

## To judge by eye, ear or measurement

No picture was judged and no sound was listened to. What is left per requirement:

- R003, R004: whether each request was written with its exact change
- R010: one owner, once per checkpoint
- R011, R012: noon picture
- R013: noon and dusk
- R014: noon with torch
- R015, R016: both at 1440x1024
- R018, R019: four pictures
- R020, R021: night picture
- R022, R023: noon picture
- R025: picture at the edge
- R027, R028: that the pictures went to the user
- R029: clip or two pictures
- R030: night picture
- R038: picture
- R039: dark picture
- R040, R041: slow pan
- R125, R126: frame rate with twenty enemies
- R127: the measurement
- R128: gain per pass
- R139: a round of play
- R141: who took the pictures
- R150: gain for effort
- R031 - R033: night clip
- R034: noon picture
- R057, R058: clip
- R059, R060: picture
- R061: clip
- R063 - R065: clip
- R070 - R077: look and sound
- R078, R079: picture
- R080, R081: picture
- R082, R083: sound
- R084 - R087: picture
- R088, R089: picture
- R102, R103: picture
- R035: picture
- R036: picture
- R042 - R045: picture each
- R046: wide picture
- R048 - R050: close-up
- R051 - R054: close-up
- R055: picture
- R056: picture
- R140: that each slice ran them
- R094: two sizes
- R095: picture
- R096: picture
- R097 - R100: picture
- R104 - R107: clip
- R109 - R112: picture each
- R114: picture
- R115, R116: picture
- R119 - R121: picture
- R122: picture
- R105, R107: the pause and loading screens are drawn by code that opens a window. The tests only look for a fade in the
  source, so they can turn green without a visible one.
- R132: the test leaves out three generators that take about 200 s or more each. From the repository root on a clean
  tree, run the following and then `git status`, which must show nothing under `dream/`:

      python tools/ui-assets/gen_hud.py
      python tools/ui-assets/gen_window.py
      python -c "import sys, pathlib; sys.path.insert(0, 'tools/audio'); import sfx_wolf; sfx_wolf.build(pathlib.Path('dream/audio'))"

Results that need a second look:

- R018, R019 are green although the midnight moon lights from where the noon sun does: the requirement asks for another
  hue or another direction.
- R025 is green, but in the noon picture the violet smoke still draws the eye.
- R040, R041: the bars were set after seeing the figures of the base.
- R046: its test of large shapes passes, perhaps only because of decals and painted patches.
- R137: the key table says a left click moves; a left click on the ground does not. Both are pinned as they are.
- R148: ten uses between the areas that exist at the base are allowed, listed in the test.

R112 looks at both screens a session can end on: the connection screen, shown with the menu off, and the main menu,
which a player normally gets. At the base the connection screen has no shipped panel or button and is an ImGui window.
In the main menu the buttons, the reason, the absence of ImGui and the way back are green; only the panel is red, as
the first page of the menu draws none.

## Tested by the nearest thing

Where a requirement could not be measured as stated, this is what its test does not see.

- R022, R023: one place, the spawn.
- R024: the war mist alone, not what the scene hands to it.
- R030: a light that casts no shadow can add a little to what is counted as kept.
- R031-R033: every whole hour for a quarter second and six seconds of midnight, not every moment.
- R034: two braziers.
- R035: the ground is measured at terrain walls, not beside house walls; house corners from the paint of the models.
- R036: the camera's side of three props.
- R037: round dotted discs in props, flora and stone only.
- R048-R050: an evenly blurred texture passes; timber, walls and roofs are told apart by shape.
- R051-R054: a few beams, one door and one window per house; R052 not the gable verges.
- R047: the border of grass and dirt only.
- R057, R058: living enemies at noon.
- R060: marks of one hue and brightness but other shapes read as the same.
- R063-R069: the shift is what the game gives for the causes, not the largest one forced; Cleave is its cast and a
  regular hit.
- R070-R077: two stages of one cast are told as two sounds; effects drawn outside `FxSimulation` are not seen.
- R082, R083: "its own" is by the contents of the sound file.
- R084-R089: only particles of `FxSimulation`.
- R090, R091, R114: "in the next frame" is read from the source of `Game`, which opens a window.
- R102, R103: a faint ring is not seen; R103 only for a wolf at midnight.
- R105, R107: see above.
- R122: the death screen is not counted as a notice.
- R125, R126: the GPU time of actors, effects and post in an empty scene, not of a frame with twenty enemies.
- R132: three generators left out, see above.
- R135, R136: enemy bite and Mend are pinned as content only; the damage of a skill by its percent.
- R137: most single keys are pinned by the key tables, not pressed.

## Open until a request to `graphics-overhaul` is taken

- R057, R058, R152: the body of a killed enemy.
- R091: the red flash of a hurt player. Only the setting is tested.
- R124: `items/items_mask.png`.

## Needs more than the slices bring

- R007: the two builds that bring the skill icons and world labels, for which no slice stands.
- R010: no slice records a golden baseline, so there is no commit to check.
- R091: besides slice S12, the request above for players.
- R109: the test finds rows only through a public static method of `MenuOptionRows`, and the `done` of slice S12
  names no brightness row, which R114 asks for.
- R124: `items/tier_ramps.json` and `.png` and `fx/dmg_digits.json` and `.png` are loaded by no code. They are noted
  for slice S13, to remove or to explain.
- R130: the base already allocates about 1 KB a frame, and no slice promises to remove it.
- R140: `check_manifest` fails at the base; its repair is a separate piece of work outside the slices.
- R149: marks, hits, mist by day and the target frame come from slices other than the one that brings the shadow switch.

## Checked

- The whole folder ran to its end in one run, with no hang or crash of the test host.
- R011, R034, R037 and R096, one of each domain, ran alone with the same result, and the filter
  `WorldLook=<id>` listed only that id's tests (`dotnet vstest --ListTests`).
- After the run `git status` was clean and no temporary folder of these tests was left. The tests draw in a hidden
  context; none starts the game.
