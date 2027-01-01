# Work log: graphics overhaul, the new figure is shaded from the real camera

- Purpose: make the steel of the new figure keep its look wherever the player stands.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: only with `DREAM_NEW_FIGURE=1`. No window was opened; the result was judged from pictures
  made in a hidden GL context.

## What was wrong

`FigureRenderer.Draw` was handed the camera's place and dropped it, and the actor pass wrote a zero eye. The actor
shader takes the view direction of every marked asset from that eye, so mirror, highlights, cloth edge and rim
changed with the place on the map where the figure stood.

## What changed

- `IActorMeshes.Begin` takes the eye, and it reaches the shader in both the silhouette and the visible pass. Shader
  files, formulas and constants are unchanged.
- `FigureEyeGlTests` holds that a figure moved together with its view and eye gives the same pixels within 2 of 255,
  and that moving only the eye changes the steel. The three places it moves to were chosen on one machine: at other
  places one to three edge pixels were seen to differ by more, and another graphics driver may round differently.
- The GL test rig uploads empty light, mist and fire-shadow lists. Their buffers held leftover memory, so a picture
  changed with the tests that had run before it. The game writes all of them itself.

## Steel, before and after

The six views of `FigurePicturesGlTests`, cuirass and sword, before → after. Brightness is luma from 0 to 1; b* is
that of CIE Lab.

| View | Pixels | p20 | Median | p95 | b* |
| --- | --- | --- | --- | --- | --- |
| standing-front | 790 | .417 → .238 | .499 → .255 | .645 → .644 | -14.5 → -4.8 |
| walking-front | 668 | .424 → .238 | .520 → .258 | .665 → .648 | -16.1 → -4.8 |
| standing-side | 437 | .401 → .239 | .472 → .285 | .636 → .647 | -12.1 → -6.5 |
| walking-side | 469 | .404 → .238 | .477 → .267 | .633 → .640 | -13.1 → -5.9 |
| standing-back | 696 | .428 → .243 | .543 → .259 | .669 → .656 | -16.8 → -5.3 |
| walking-back | 703 | .414 → .238 | .499 → .258 | .665 → .657 | -15.2 → -5.2 |
| all | 3,763 | .412 → .239 | .503 → .261 | .649 → .651 | -14.6 → -5.3 |
| D-75 | | | .38 to .44 | at least 2 × p20, at most .90 | at most half of before |

To measure again, run from bash at the root of the checkout. The numbers are written to `steel.txt` in the folder:

```bash
DREAM_NEW_FIGURE=1 DREAM_FIGURE_PICTURES=<folder> G:/gascity/rigs/dream/bin/dream-gate test-files \
  dream.Tests/Rendering/Outfit/FigurePicturesGlTests.cs dream.Tests/Rendering/Outfit/FigureEyeSteelGlTests.cs
```

## What the steel work needs to decide

Contrast (p95 is 2.7 times p20) and blue are now within D-75. The median is below it, so the steel has to be lifted,
not darkened. Skin, cloth and leather are clearly darker in the pictures too.

## To try it

With `DREAM_NEW_FIGURE=1`, wear the cuirass and sword by day and walk across the map: the steel should keep its
look. This was not run for this work.
