# Work log: the real-time stall tests run alone

- Purpose: the full suite's own load could turn the send-stall and steady-delay loopback tests red although the game
  was right.
- Status: on `test/realtime-stall-tests-run-alone`, not merged. Only
  `Wave8CommandStallCorrectionLoopbackTests.cs` changed; no game code.

## Cause

- Both tests judge only a run in which neither client nor server dropped a tick, and try five times at most. In the
  parallel pool they started with the suite, when the PC is busiest.
- Red full run on `790418c9`: 12384 passed, 1 failed. Send stall found no valid run in five, after 52 s. Dropped
  ticks per try, client/server: 5/4, 1/1, 42/40, 61/61, 69/70.
- A full run on the base `21d16745` was green (11600 passed, 0 failed, 5 m 36 s), but both tests lost their first try:
  send stall dropped 10/9 (21.1 s), steady delay 5/6 (26.5 s). In a run of the file by itself neither dropped a tick
  (7.2 s and 9.2 s).

## What changed

- The two tests are in `Wave8RealTimeStallLoopbackTests`, in the collection `TimingSensitive`, which runs after the
  parallel part, one class at a time. The other four tests stay in the pool.
- No assert, limit, number of tries or rule for a valid run changed.

## Checked

- Full run with the change: 11600 passed, 0 failed, 256 skipped, 5 m 34 s. Send stall and steady delay each passed on
  the first try with nothing dropped (0/0), in 4.6 s and 6.5 s, after the four other tests had ended. Together they
  added about 11 s to the part that runs alone.
- The opt-in `StallTable_At64HzAnd32Hz`, which calls the harness by reflection, passes. In the same file
  `PushIntoAFrozenCube_PredictionCorrections_FreezeOnVsOff` fails ("No open walk from the spawn").

## Still possible

- Running alone keeps the suite's load away, not that of other programs. One run of the file, right after which the PC
  was at 99 % CPU with another build and test run, found no valid run of steady delay in five. Dropped ticks per try,
  client/server: 22/0, 113/0, 2/0, 1/0, 282/0. With the PC quiet the same command passed, and send stall needed three
  tries (4/4, 20/32, 0/0).
