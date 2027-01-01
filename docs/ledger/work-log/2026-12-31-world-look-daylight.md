# Work log: world look daylight

- Purpose: at noon the camera saw unlit walls, a held torch outshone the sun and the smoke past the map edge was the
  loudest thing on the screen.
- Status: on `feat/world-look-daylight`, not merged.

## What changed

- The noon sun is 50° high on the camera's side, so both walls the play camera sees are lit. The day is exposed
  brighter, and dawn, dusk and twilight have colours of their own. The night keeps its strength.
- Held lights and lamps are dimmed by day, down to 0.15 at noon. Braziers and effect flashes are unchanged.
- The smoke past the map edge is quieter, more so by day. `LookPass.EdgeSmoke` can turn it off; nothing publishes that
  switch yet.
- The frame's hour is read back from its sun (`SkyHour`) and held by the scene as one `DayLook`.
- The war mist's structural test now allows drawing before it. The war mist itself is unchanged.

## Checked

- Unit tests cover the sun, exposure, the night strength, the smoke's loudness, the hour and the dimming.
- `enginelook.py` and `check_actors.py` pass. `check_char.py` still reports its 2 `Bone albedo` clippings and
  `check_sources.py` its 3 unclassified reads in `enginelook.py`, as before this change.
- No game window was opened and no picture was taken, so no look is verified.
- The system's acceptance tests for these requirements are not on the shared branch yet, so none of them is proven.
  R020 passes only with its corrected test, which compares the moon by strength times height. R026 stays red until the
  lighter war mist by day arrives, and the Options rows of R128 until the settings rows do.

## Pictures to take

- The edge smoke before and after, at `tod:12` and `tod:22`.
- By eye: both cottage walls, player and wolf against grass and dirt, a torch at noon, a house outline at night, dawn
  and dusk, and a hovered enemy at noon (its rim has less room under the higher exposure).
- Golden scenes that move: `spawn-noon`, `wolf-staged`, `spawn-night`. No baseline was written.
