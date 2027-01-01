# Work log: send-stall tests on a busy PC

- Purpose: the send-stall, steady-delay and snapshot-rate loopback tests turned red on a busy PC although the game was
  right.
- Status: on `test/loopback-stall-tests-measure-game`, not merged. Only
  `Wave8CommandStallCorrectionLoopbackTests.cs` changed; no game code.

## Cause

- The client counts idle ticks over the whole run. A server that cannot keep real time acknowledges late, the client
  rightly idles more ticks because of the ack lag, and the tests counted them as the stall's own. The stall can also last
  longer than 64 ticks when one frame catches up several.
- Reproduced with 12 to 16 spinning threads on 16 logical CPUs: send stall counted 57 to 145 idle ticks against a range
  of 40 to 56 while the server dropped 11 to over 100 ticks. Steady delay counted up to 191 idle ticks against 0.
- With no load the client still drops 37 to 68 ticks once, while it applies the join.

## What changed

- A run is valid when neither its client nor its server dropped a tick between the join hitch and one server tick past
  the end of the run. An invalid run is measured again, five runs in all; then the test fails and says the PC was too
  busy. A valid run decides at once, and no assert on the game is retried. Snapshot rate judges a pair only when both
  runs are valid.
- Send stall counts the idle ticks inside the stall and compares them with the stall's real length minus the repeat
  window of 16, within 8. For a stall of 64 ticks that is the old range. The whole run's count is held to the same range
  without the ticks the ack lag alone idled, and the client must have walked again: fewer than 32 idle ticks in a row at
  the end of the run.

## A late answer without a dropped tick

- The first version held the whole run's count, ack lag included, to the range. The integration gate was then red on send
  stall: a run with no dropped tick counted 59 idle ticks against 40 to 56, 7 of them by the ack lag alone. So a late
  answer the client rightly idles can happen in a run that kept real time.
- Trial, send backlog that stays at its worst: 48 of 64 idle in the stall, 145 over the run (0 by ack lag), red on the
  whole run's range. Trial, acknowledgement frozen at the stall: 48 of 64, 145 over the run (97 by ack lag), red because
  the client did not walk again. Both runs dropped no tick. Neither change is committed.
- Send stall passed 10 times in a row alone and 10 times beside 12 busy threads. One of the loaded runs counted 60 idle
  ticks, 12 by the ack lag, which the first version would have failed.

## Checked

- With both idle probes taken out of the harness for a trial, send stall failed on a valid first run: 0 idle ticks of 64
  in the stall, nothing dropped. Network stall failed too.
- Both classes pass alone, 7 of 7.
- 28 repetitions of the three tests under 12 and 16 spinning threads: 27 green. One steady-delay repetition at 16
  threads ran past the harness's 40 s limit. No valid run failed and no repetition ran out of valid runs. Send stall was
  12 of 12, snapshot rate 4 of 4, steady delay 11 of 12. Two steady repetitions were valid only on the fifth run.
- A forced invalid report gave five runs and then the "No run kept real time" message.
- The opt-in `StallTable_At64HzAnd32Hz`, which calls the harness by reflection, passes. In the same file
  `PushIntoAFrozenCube_PredictionCorrections_FreezeOnVsOff` fails with and without this change.
- `test-all` on `834cd097`: 11366 passed, 0 failed, 48 skipped. Later runs of the integration gate on that test code were
  red on send stall, as above.

## Still possible

- Under heavy load a scenario can exceed the 40 s limit, or find no valid run in five.
