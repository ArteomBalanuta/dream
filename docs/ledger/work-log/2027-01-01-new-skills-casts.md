# Work log: the server casts all eight new skills

- Purpose: every rule of the eight new skills on the server: hits, cost, lock, early ends, War Cry and the saved place.
- Status: on `feat/new-skills-server-casting`, not merged.

## What works

- Each of the eight can be cast in Combat mode with any weapon or bare hands. An accepted cast pays mana and cooldown
  once; a refused one says why and costs nothing.
- The server decides every hit: both turns of Whirlwind, the wave of Ground Slam, the ring of Frost Nova and the bolts
  of Multishot from where they were let go, and Falling Star at the place it was called.
- Each skill locks attacks and other skills to its last locked tick. Death, leaving Combat mode and disconnecting end
  it without a refund.
- War Cry raises all damage the player deals by a quarter for ten seconds. Death and disconnecting end it.
- A player who leaves or is saved during a leap or dash comes back at the take-off.
- Other players are told of casts, early ends and strengthenings, also when they join in the middle.
- A stored skill bar with new skills is the same after a restart. There is no new database version.

## Not visible or not right yet

- The client sends the six skills other than Dash Strike and Leap Slam without an aim. They go the way the player
  faces, and Falling Star is always refused as "invalid aim direction".
- The client does not hold its own body during the six, but the server does: who walks while casting one that stands
  fast is pulled back.
- War Cry's aura and most pictures of the six are not shown.
- A leap or dash passes through walls, so a Dash Strike can hit what stands behind one.

## Cost of a server tick

The difference that casting makes at the 99th percentile, with 25 seats casting among 60 enemies for 64 s of game time
(limit 0.5 ms): 1.067 ms in one run and 0.359, 0.261 and 0.349 ms in the three runs after it, all of the same code. The
difference of the means was 0.137, 0.108, 0.057 and 0.071 ms. The machine was doing other work, so the numbers are
provisional; they count only from a run alone:

`DREAM_LOAD_TEST=1 dream-gate test-files dream.Tests/Load/SkillCastLoadTests.cs`

Running casts allocate nothing on ticks without a start or a hit.

## Checked

- Automated tests only, among them all eight over a real connection with a second client and one who joins in the
  middle, without added latency.
- Of the 51 requirements of this part, the acceptance tests pass 48. The other three are not shown:
  - allocation per frame on the client: its Falling Star is refused for the missing aim;
  - no hit through walls: Dash Strike's body passes through them;
  - what a late joiner is told: the test itself fails while writing the received message out as JSON. The server's
    side of it is covered by `SkillCastLoopbackTests`.
- No game window was opened, and no capture or golden scene was run. The look is not verified.
