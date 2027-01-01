# Work log: graphics overhaul, remote players walk when their drawn body does

- Purpose: make everything motion is told about a remote player's movement belong to the body that is drawn.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: only with `DREAM_NEW_FIGURE=1`. No window was opened; the look in the game is unverified.

## What was wrong

A remote player is drawn from the tick buffer, some ticks behind the newest snapshot. Velocity, move intent and
grounded came from that snapshot, so the new figure walked on the spot before it moved and slid in the idle pose
before it stopped. In a jump, grounded did not match the drawn feet.

## What changed

- The presenter reads the buffer's motion at the render tick of the pose and hands it on as
  `RemotePlayerPresentationState.DrawnMotion`. Velocity and move intent come from it.
- Grounded comes from a ground probe below the drawn feet, by the rule the local player already used.
- The old figure and remote footstep sounds still read the newest snapshot's fields, which are unchanged.

## Numbers, before and after

One frame per tick, a snapshot every 2 ticks, a walk of 64 ticks starting at an even tick. The ranges are frames.
"Slid" is how far the body still moved with the legs idle.

| Render delay, speed | Body moves | Walk clip before | Slid before | Walk clip after | Slid after |
| --- | --- | --- | --- | --- | --- |
| 6 ticks, 1.72 units/s | 47 to 111 | 42 to 106 | .11 | 46 to 111 | 0 |
| 6 ticks, 4.0 units/s | 47 to 111 | 42 to 106 | .25 | 46 to 111 | 0 |
| 12 ticks, 1.72 units/s | 53 to 117 | 42 to 106 | .27 | 52 to 117 | 0 |
| 12 ticks, 4.0 units/s | 53 to 117 | 42 to 106 | .63 | 52 to 117 | 0 |

Starting at an odd tick, the legs after the change also start one frame before the body and stop with it.

In a jump of 40 ticks, grounded was wrong in 13 frames at a delay of 6 and 25 at a delay of 12; it is now wrong in
none. The tests hold the velocity handed over within .01 units/s of the drawn body's.

## What later movement and presentation work finds

- `DrawnMotion` is a `TickMotion`: `Velocity`, `StillMovingAtNewest` and `RunDry`. It is zero and false below two
  samples, as after a join or a respawn.
- A buffer that has run dry gives velocity zero and keeps the move intent of the newest sample.
- `IsMoving`, `Airborne`, `HorizontalSpeed` and `TravelDirection` are still those of the newest snapshot. Remote
  footstep sounds go by `Airborne`.
- Remote casts are still not handed to motion.

## To try it

Run two clients, the watching one with `DREAM_NEW_FIGURE=1`, and have the other player walk, stop and jump. Its
legs should start and stop with its body. This was not run for this work.
