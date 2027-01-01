# Work log: R138's test reads the join message as the game sends it

- Purpose: the test for "a late arrival learns of running casts" (R138) stopped with an exception before it measured
  anything.
- Status: on `test/late-arrival-join-message-as-sent`, not merged. **R138 is not proven.**

## What works

- The test reads the received bytes of each message instead of writing the decoded message back to text, which failed
  on an OpenTK vector.
- Its measures recognize the protocol's camel-case names. Their numbers, conditions and messages are unchanged.
- The late client's join now tells of the running Whirlwind and War Cry's strengthening.

## Not visible or not right yet

- The late scene shows no aura, so the join test stays red:
  `R138: the late scene shows no aura: 6 pixels around the figure differ, idle noise 1`.
- The expected end of the strengthening is counted from Whirlwind's strike tick instead of War Cry's own. The allowance
  covers the difference today.
- A cry that ended early would also count as a strengthening: its end tick and percentage are not checked.

## Checked

- `R138_LateArrivalsSeeRunningCastsTests.cs` with `DREAM_ACCEPTANCE=1`: 1 passed (the measures' examples), 1 failed
  (the join test, for the aura above). Without that variable both tests are skipped.
- `setup`, `lint` and `build` of the gate passed. The Fast tier was not run with this change.
- No game window was opened and no capture or golden scene was run.

## For the eye

- Join during a Whirlwind under War Cry and look for the aura around the caster. It is expected to be missing until
  the skill looks are in.
