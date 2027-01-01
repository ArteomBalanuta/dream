# Work log: graphics overhaul, the first figure through every layer

- Purpose: ship one body, one sword, one cuirass and two clips in the new format, and draw them in the game,
  so that every layer between an art module and the screen is used once.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: none by default. `DREAM_NEW_FIGURE=1` draws the new figure. No window was opened; the
  figure was judged from pictures only.

## What exists now

- **Art:** `players/human.glb`, the plain sword and the plate cuirass (27 worn and 23 held ids in the shipped
  catalogue; only these two have a model), the clips `idle` and `forward-walk`, and the table of 16 fit poses.
  The body's distance field is the same on both sides.
- **Drawing:** `ActorMeshes` joins the loader and the actor pass; `FigureRenderer` draws the shipped files, with
  stand-ins for what has no file or is still loading. The warm-up loads the body and items only with the new
  figure.
- **Motion:** `ActorMotionSystem` plays idle and the walk by distance, with the blend table's fades, and keeps
  the lowest sole on the ground. Idle starts at its beginning when it returns after a walk.
- **Tools:** `ClipPlayer` poses what the game poses; `tests/clips/check_play_parity.py` holds 20 moments that
  `ClipPlayerParityTests` reads.
- **Pictures:** `DREAM_FIGURE_PICTURES=<folder>` runs `FigurePicturesGlTests`; run it with `DREAM_NEW_FIGURE=0`
  and `=1` to compare the figures.

## To try it

```powershell
$env:DREAM_NEW_FIGURE = '1'; just run
.\capture.ps1 -Out new-figure.png
```

Equip the sword and cuirass and look at standing and walking. Neither command was run for this work.

## Measured numbers

**Python against the game**, at 20 moments of idle, walk and both changes: within .005 units and 0.5 degrees.

**Gate time:** `pygates.ps1 -Group art -Throttle 4`: 33 gates, 0 failed, 137 s (limit 180 s). The slowest are the
shipped items check and the cuirass check.

**Baked shading of the cuirass.** At rest its sleeves hang against its hip plates, and each baked a black patch on
the other. A worn piece (charts named `group.piece`) is now shaded by itself, by the pieces rigid on its joint and
by the body parts that keep their place under it; other pieces darken it no further than .46. Over the 16 fit
poses, no outward place that is shown head on is below .45, except two at the widest of the hips where the belt
folds back on itself (.42, named in the check with .41). Without the .46 limit, 156 of about 7,400 places are
below .45, most of them creases under the fauld lames and on the sleeves.

**Body over the fit poses:** stretch 3.55 at the 99.9th percentile (`side-high`), longest 5.06; the design asks
2.6 and 6 of the finished body. Over the ends of the joint ranges: 2.64 and 3.51.

**What hiding the ten regions under the cuirass opens**, as shares of the figure's pixels, worst view of each.
"Skin in front" and the two gap columns are over the 16 fit poses; "standing, walking" is the .05 gap over rest
and the two clips. A gap is hidden skin with no suit or kept body close behind it.

| Region | Skin in front | Gap within .05 | Gap within .10 | Standing, walking |
| --- | --- | --- | --- | --- |
| chest | .71% | .31% | .13% | .12% |
| belly | .26% | .013% | .013% | 0 |
| shoulder l | .57% | .041% | .041% | .060% |
| shoulder r | .20% | .042% | .042% | .055% |
| upper arm l | .21% | 0 | 0 | 0 |
| upper arm r | .25% | .022% | 0 | 0 |
| elbow l | .16% | .022% | .022% | 0 |
| elbow r | .06% | .021% | .021% | 0 |
| upper forearm l | .06% | .014% | .014% | 0 |
| upper forearm r | .08% | .079% | .059% | 0 |

The check allows .2% within .10 over the fit poses and .2% within .05 standing and walking; the chest's .31%
within .05 over the fit poses is reported, not held. No pose opens a hole through the figure. One-pixel lines
where the outline moves in: chest 1 pixel (`arms-out-turned`), left shoulder 3 and 1 (`side-high`), right
shoulder 2 and 2 (`side-high`), right elbow 1 (`stride`).

## What later work needs

- The finished plate set has to close the gaps and the strict column above, the chest first, and should remove
  the belt's fold.
- A new worn item is shaded by the rule above, which reads the piece and arm names in `artkit/light.py`.
- The finished body has to bring the stretch to the design's figures.
- `figure/player.py` still measures the left half only; its comment on the two halves is out of date.
- The `jointRange` of a shipped clip and the node rule apply to every new clip.

## Unfinished on purpose

The still actions of the requirement, the run and the other directions of travel (all use the forward walk),
stand-ins for every item but two, plain colours, no face, no foot lock or leg IK, and the old villagers beside
new players. Stand-ins are built on the render thread at first use; a hitch is possible and was not measured.

The pictures have no ground and no shadows, and the old figure comes out much darker in them than the new one.

## Acceptance

`tools/dev/acceptance.ps1` for the 42 requirement ids of this slice, at the base `bd47f934` and at this head.
No test that passed at the base fails here. C#: 12 of 32 failed at the base, 7 here. Python: 13 files failed at
the base, 9 here. What is still red, and what completes it:

| Red | Completed by |
| --- | --- |
| R153: slide at the faster speeds, strafe and backpedal clips | movement, feet and cloth |
| R075: hit flinch and jump tuck | movement, feet and cloth |
| R079: villager models | the three villagers |
| R129, R268: new icons in the inventory and quickbar | item icons and the later sets |
| R041, R091, R093, R094: upper arms, helm openings, wings and wisp | the plate set and the other worn items |
| R269: new drop design | item checks, drops and icons |
| R270: flame points | attacks and casts, and the other held items |
| R172 to R177: enemies | enemies move, bite and react |
| R267: build guards | geared captures and documents |
| R025, R030 to R033, R256, R272: the order of the history | the art library, the plate set and the other sets |
| R225: limit numbers | item checks and builders |
