# Work log: graphics overhaul, the new figure moves

- Purpose: give the new figure its movement: gaits, starts, stops, turns, jumps, hits, deaths, feet and cloth.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: only with `DREAM_NEW_FIGURE=1`. The old figure is unchanged. No window was opened.
- Nobody has judged the look. Pictures and tests do not stand in for playing it.

## What changed

- Movement clips for every direction at walk, run and sprint, idle and its variations, start, stop, turn, jump,
  four hit reactions and two deaths.
- Motion runs in stages: blend, stride turn, lean, additive layers, feet, hands, helper joints and cloth.
- The model takes its facing at once. Hips and legs follow at no more than 14 degrees a frame.
- For a moment after a change of movement, legs and arms are held to about 11 degrees a frame. A planted foot
  that the leg cannot follow gives way over some frames.
- A step sounds when a falling sole is seen to land, not only once the foot is planted.
- A running hit reaction goes out with the blend into the fall.
- A foot stays in the air until it has turned when the body stops, and the hips stay longer when a jump starts
  from standing, by the speed of the jump.
- Cloth collides along its whole links and comes to rest on a body that breathes.

## Lean

The steady run stands upright on purpose: R158 asks for a neck less than .022 units forward at run speed, so
that the lean at a start can be told. The run clip leaned 15 degrees and tilted 7.5; it now leans 4.5 and tilts
3.5. Six degrees still missed (.028). Walk keeps 2.5 degrees and sprint 21.

The lean from acceleration is now .85 degrees per unit/s2 along the travel, at most 9, and 1.0 across it, at
most 7.5. The design (`motion 4`) had .35 for both, at most 9 and 6, with which R157 and R158 fail.

## Measured against the limits

Clip values are the worst over all shipped clips.

| Measure | Value | Limit |
| --- | --- | --- |
| size of all clips | 618,088 B | 2,500,000 B |
| sole under ground, clips | .0024 | .005 |
| gait slide / ground speed, clips | .056 | .08 |
| hit joint step in a frame, clips | 8.4 degrees | 12 |
| cloth cost, Release, per player and frame | 15.5 us of 19.6 us for the whole solve | about 20 us (estimate) |
| allocations of eight players after warm-up | 0 B | 0 B |
| change of movement, joint step beyond the movements | 11.5 degrees | 12 (R136) |
| cloth pins inside a thigh in strafes | .0539 | .055 (the test's own bound) |
| stop from a walk or run, joint away from idle | 0.0 degrees | 3 (R137) |
| settled hem on a breathing body | .010 and .018 | .02 |

## Acceptance and tests

The 45 ids of `dream-gate acceptance`: at the base 98 of 243 tests were red (41 ids; R008, R076, R259 and R271
were measured there apart, one red). On the finished work 260 of 263 pass. The three red ones all wait for an
attack that plays:

- `R162_AnActionGoesOnThroughAHit` for swing and cast.
- `A_remote_player_moves_and_is_drawn_as_well_as_the_local_one`, red at the base too, there and here with
  `R076: the attack moved no joint by 0.05 rig units, only 0`.

The motion and clip unit tests pass (517 of 517) and lint is green. The full suite was not run here.

Little room is left on two measures: the pins (.0539 of .055) and the change of movement (11.5 of 12 degrees).
At 30 and 60 frames a second the hem still differs by up to .039 in the first 1.5 s after a start.

## For the skill work that follows

- `LegsClip`, `LegsSeconds` and `LegsLed` are in place for skills whose legs the velocity leads. No shipped clip
  uses them yet.
- The overlays (`OverlayRun`) carry start, stop, landing on the run and turning on the spot.
- `R162_AnActionGoesOnThroughAHit` stays red for swing and cast until their clips exist.

## Clips that still do not convince

- `die-back`: the neck reads long and the arms stick out while lying.
- `start`, `jump-land-run` and `turn-left` hardly differ from standing.
- `hit-back` reads as a shrug.
- `jump-fall` is nearly still.
- `back-run`: the arms hardly move. `back-sprint` meets the numbers and still looks odd.
- Strafes: the legs pass cleanly, but the crossover looks twisted.

## To look at

With `DREAM_NEW_FIGURE=1`:

1. Walk, run, sprint and strafe. The run is upright and the sprint leans hard: watch the change between them.
2. Start and stop, and turn into a curve at run and sprint.
3. Turn in place, also by half a circle.
4. Jump standing, on the run and from a ledge.
5. Be hit from the front, the side and behind, and die both ways.
6. Turn with a cloak on, then stand still and watch it come to rest.

The view is always isometric, so the step test at 144 frames a second compares two identical views.
