# Work log: graphics overhaul, the real-time stall tests run alone

- Purpose: keep the suite's own load from turning the full test run red.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: none. Only one test file changed.

## What was wrong

- `SendStall_OneSecond_ClientIdlesPastTheRepeatWindow_AndTheServerSkipsEveryStarvedTick` and
  `SteadyPlayOver200MsDelay_NeverTriggersTheIdleMirror` count only a run in which neither client nor server drops a
  tick after the join, and try five times.
- At `790418c9`, `dream-gate test-all` had 1 failed and 12384 passed. The send stall test failed after 52 s with
  "No run kept real time in 5 tries". Dropped ticks per try, client/server: 5/4, 1/1, 42/40, 61/61, 69/70.
- It came and went: the run at `d3414e28` was green.
- Cause: the two tests ran in the parallel pool and started with the suite, when the PC is busiest.

## What changed

All in `dream.Tests/Integration/Wave8CommandStallCorrectionLoopbackTests.cs`:

- The two tests and the three limits only the send stall test uses moved to a new class,
  `Wave8RealTimeStallLoopbackTests`, in the `TimingSensitive` collection. It runs alone, after the parallel part.
- The other four tests stay in the parallel pool. The shared harness stays in the old class.
- No assertion, limit, number of tries or rule for a valid run changed.

The change was made on `world-look` and taken from there with `git cherry-pick -x` (commit `d22b3d70`), so the file is
the same on both branches.

## Measured here

One `dream-gate test-all` on `1f6c23f9`: 12394 passed, 0 failed, 219 skipped, 5 m 31 s.

| Test | Tries | Dropped ticks, client/server | Seconds |
| --- | --- | --- | --- |
| send stall | 1 | 0/0 | 4.3 |
| steady delay | 1 | 0/0 | 6.2 |

Both started after the last of the four remaining tests of the old class had ended. Together they add 10.5 s to the
serial part.

## What can still happen

Another program that keeps the PC busy during the serial part can still make a try invalid.
