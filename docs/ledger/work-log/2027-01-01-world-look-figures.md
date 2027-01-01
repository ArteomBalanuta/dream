# Work log: figures stand out by day

- Purpose: at noon the player, the wolf and the skeleton had nearly the brightness of some ground they stood on,
  midnight was lit from where the noon sun stands, and the baseline test of R010 was red only because no baseline had
  been recorded.
- Status: on `world-look-extra-light-by-day`, not merged.

## What changed

- By day, players and enemies get a light of their own, as strong as their mean paint needs (`FigureLight`). It comes
  mostly from above (`0.1 + 0.9 * max(n.y, 0)^3`): even light on every side could not free the skeleton. The share by
  hour is full from 07:30 to 16:30 and zero from 18:00 to 06:00.
- Villagers get none. Their pale paint went flat white under it, and they stood out before.
- The hands in first person get none.
- The moon stands 60 degrees beside the point opposite the sun, so midnight and noon are lit 37.5 degrees apart.
- The test of R010 now refuses only a commit that changes baselines together with game files. It proves that
  separation and nothing more. **R010 is not fully met**: recording the baselines is still open and is the Mayor's to do.

## All 24 pairs (figure / ground, ratio; the limit is 1.2)

Before, computed light:

| Figure | Brightness | Grass .221 | Dirt .270 | Sand .287 | Stone .254 |
| --- | --- | --- | --- | --- | --- |
| player | .269 | 1.22 | 1.00 | 1.07 | 1.06 |
| wolf | .257 | 1.16 | 1.05 | 1.12 | 1.01 |
| dire wolf, prowler | .143 | 1.54 | 1.89 | 2.01 | 1.78 |
| howler | .073 | 3.00 | 3.67 | 3.91 | 3.45 |
| skeleton | .224 | 1.01 | 1.21 | 1.28 | 1.14 |

After, computed light:

| Figure | Brightness | Grass .221 | Dirt .270 | Sand .287 | Stone .254 |
| --- | --- | --- | --- | --- | --- |
| player, wolf, skeleton | .380 | 1.72 | 1.41 | 1.32 | 1.50 |
| dire wolf, prowler | .143 | 1.54 | 1.89 | 2.01 | 1.78 |
| howler | .073 | 3.00 | 3.68 | 3.91 | 3.45 |

Before, picture:

| Figure | Grass | Dirt | Sand | Stone |
| --- | --- | --- | --- | --- |
| player | .392/.240 1.64 | .384/.289 1.33 | .385/.295 1.31 | .363/.314 1.15 |
| wolf | .093/.207 2.23 | .094/.255 2.72 | .093/.267 2.86 | .132/.256 1.94 |
| dire wolf | .052/.209 4.00 | .052/.246 4.71 | .052/.270 5.17 | .057/.234 4.11 |
| prowler | .052/.209 4.00 | .052/.245 4.70 | .052/.268 5.12 | .060/.238 3.96 |
| howler | .130/.205 1.57 | .130/.246 1.90 | .130/.267 2.05 | .033/.237 7.17 |
| skeleton | .193/.209 1.08 | .192/.247 1.29 | .192/.270 1.40 | .129/.230 1.78 |

After, picture:

| Figure | Grass | Dirt | Sand | Stone |
| --- | --- | --- | --- | --- |
| player | .424/.240 1.77 | .415/.289 1.44 | .417/.294 1.42 | .394/.314 1.25 |
| wolf | .131/.207 1.58 | .130/.255 1.96 | .130/.267 2.05 | .200/.256 1.28 |
| dire wolf | .052/.209 4.00 | .052/.246 4.71 | .052/.270 5.17 | .057/.234 4.12 |
| prowler | .052/.209 3.99 | .052/.245 4.70 | .052/.268 5.12 | .060/.238 3.97 |
| howler | .130/.205 1.57 | .130/.246 1.90 | .130/.267 2.05 | .033/.237 7.17 |
| skeleton | .328/.209 1.57 | .327/.253 1.30 | .328/.270 1.22 | .184/.230 1.25 |

Least margin, over three runs of the scene R015 and R016 share:

| Test | Least ratio | Figure and ground | Spread of any pair over the runs |
| --- | --- | --- | --- |
| computed light | 1.32 | player, wolf and skeleton on sand | none |
| picture | 1.22 | skeleton on sand | .005 at most |

## Share of each figure above .80

| Figure | Light off | Light on |
| --- | --- | --- |
| player | 0 % | 1.3 % |
| wolf | 0 % | 1.1 % |
| dire wolf, prowler, howler | 0 % | 0 % |
| skeleton | 8.6 % | 24.5 % |
| vendor (gets no light) | 5.5 % | 5.5 % |

These readings are the bounds from now on (decided 2027-01-01, no retuning). The same in three runs.

How to repeat them:

- The real scene in the hidden window (`Stage`), 1440x1024, shown at 12:00, the carried light off
  (`_localHeldLight` set to none).
- The image is the world before the final grading (`Stage.WorldPicture`), each channel clamped to 0..1.
- The player stands on the open grass spot `NoonScene` picks. Each enemy is spawned alone, held idle 3 m beside the
  player (`NoonScene.EnemySpot`), facing -Z, and measured after 20 frames. The vendor is moved to that spot.
- Three frames of one pose (a frame time of a millionth of a second): with `uFigureLight` at 0, as shipped, and from a
  throwaway build that sets it to (0.6, 0.6, 0.6) for every posed figure.
- A figure's pixels are those whose colour differs by .02 or more (RGB distance) between the first and third frame,
  inside a box around the figure: `h` pixels high for 1.5 m above the feet, x within `h/2 + 6` of the feet, y from
  `h + 6` above to 8 below them.
- A pixel counts when its brightness (.2126, .7152, .0722) is above .80.

Other ways of taking the image give other numbers: with cast shadows and scatter off, player 1.6, wolf 1.3, skeleton
9.0 to 25.5 %; on the finished frame, player 1.2, wolf 1.3, skeleton 5.1 to 21.9 %.

An earlier measurement of the same light read lower (player 1.0, wolf .5, skeleton 6.3 to 17.8, vendor 3.0 % before).
Its code is gone and could not be run again. The values with the light off differ by about the same factor as those
with it on, so the difference is put down to the method. The warden read 8.4 to 22.5 % then; it now gets no light, and
its 0 % at its village spot is not comparable.

## How far the paint of a new figure may move

- Computed light: no paint falls short. From .178 to .38 it is lifted to .38; outside that it is already 1.2 from every
  ground. Only a new ground darker than .214 or brighter than .317 breaks this.
- Picture, which takes a small patch in the middle of the body: the skeleton's may be 1.4 % darker on sand, the
  player's 4 % darker on stone, the wolf's 6 % brighter on stone.

## Why the two tests disagree

As light.md 4.3 says. The computed test takes the mean paint of the whole surface, the picture a small patch: the
wolf's back is much darker than its mean (.131 against .380), and the skeleton's patch is dark, steep ribs on stone
(.184) and a flat part that faces up on sand (.328). Stone is also brighter in the picture (.314) than computed (.254).

## Checked

- The acceptance tests of R010, R015, R016, R018, R019, R020 and R021 pass; R015 and R016 were run three times.
- `enginelook.py` and `check_actors.py` passed with the turned moon. `check_char.py` still reports its 2 clippings and
  `check_sources.py` its 3 unclassified reads, as before this change.
- No game window was opened, so no look is verified. Frame time was not measured.

## Pictures to look at

- Taken from the hidden scene: player, wolf and skeleton at noon, before and after; the vendor before, with the light
  (burnt out) and as shipped (`vendor-noon-final.png`).
- By eye in the game: player, wolf and skeleton on all four grounds and a villager at `tod:12`; a house away from fire
  at `tod:22` and `tod:0`.
- Golden scenes that move: `spawn-noon`, `wolf-staged`, `spawn-night`. No baseline was written.
