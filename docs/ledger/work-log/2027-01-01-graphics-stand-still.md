# Work log: graphics overhaul, a figure that stands still stands in idle

- Purpose: stop the new figure from freezing in mid-stride when its body stands while a key is held.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: only with `DREAM_NEW_FIGURE=1`. The old figure is unchanged. No window was opened.

## What was wrong

With W against a wall, or Space or left Ctrl still held after W was released, the figure stopped with one foot
in the air and stayed so until the key was let go. The walk ended only when no movement was wanted, and the
stride follows the drawn distance, so a body that did not move kept the pose it had.

## The rule now

A wanted movement keeps the walk for 0.15 s of a speed below the end speed (.21 units/s). After that the
figure fades into idle as after any stop, and walks again once the body moves above the start speed
(.35 units/s). The time is counted per actor, from zero for each standstill and after a fresh start. Without a
wanted movement a stop idles at once, as before. A reversal of direction stays in the walk: with the scene's
own input and physics at 60 frames a second it is slow for 1 frame at a walk and 2 with Shift.

## What later work needs

- The movement work that takes over `LocomotionSelector` has to keep this rule and its 0.15 s.
- `IsMoving` in `PlayScene.Update.cs` still counts Space and Ctrl as movement. The rule covers what that
  causes.
- A remote player whose snapshots stop still shows the walk: its velocity comes from the newest snapshot and
  does not fall to zero. It needs the remote movement work too; after that this rule applies to it.
- One frame of 0.15 to 0.25 s that falls on the slow moment of a reversal can start the fade into idle, which is
  taken back in the next frame. Accepted.

## To look at

With `DREAM_NEW_FIGURE=1`, hold W against a wall, and end a run with a jump while holding Space. Both should
settle into idle. Turning back from W to S should not stop in between. None of this was looked at in the game.
