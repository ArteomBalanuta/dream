---
name: capturing-dream-screenshots
description: Captures in-engine PNG screenshots of the Dream desktop client with DREAM_HUD_CAPTURE and DREAM_HUD_CAPTURE_SCRIPT, auto-connecting runs that may go in parallel (one data dir each), for visual verification of assets, lighting, HUD and gameplay. Use when you need to see a change in the real game, compare noon and night or scatter on and off, measure a frame with check_look.py, or diagnose a capture that hangs or writes no PNG.
---

# Capturing Dream Screenshots

A capture run is a normal `dream.exe` that connects to its own integrated server, plays a scripted list of steps,
writes `NN-<step>.png` of the real back buffer, and closes itself. The full step vocabulary is in
`docs/configuration.md`, section "HUD (classic and ImGui)"; the traps are in "Capture traps" just below it.

## Rules

- Every launch is a capture run: `DREAM_AUTO_CONNECT=1`, `DREAM_HUD_CAPTURE=<dir>`, `DREAM_HUD_CAPTURE_SCRIPT=...`,
  `DREAM_AUDIO=0`. It exits by itself, and the window opens without focus. Never launch a bare `dream.exe` that sits on
  the connect screen or main menu.
- One `dream.exe` per data dir. The helper gives every run its own `DREAM_DATA_DIR` (default
  `<OutRoot>\<Name>\data`, wiped before the run), so runs with distinct `-Name` may run in parallel. Two runs on one
  data dir lock the same world and the second hangs to its timeout. Never kill a `dream.exe` you did not start; kill
  only your own, and only after its timeout.
- Never set `DREAM_SERVER_HOST` (it switches to a remote server) and never edit `dream/config/desktop-client.txt`.
- The default identity lives in the data dir, so it is fresh with the world. Pass `-IdentityFile` only to share one
  identity across runs that also share a kept data dir (`-KeepData`); a fresh identity against an old database is
  rejected with "That character belongs to someone else".
- No colons in any filename or path you set (the drive letter excepted), the data dir and identity file included.
- Use a bin built inside the checkout under test. The world no longer lives under the bin folder (it is in the data
  dir), but never capture against another worktree's binaries.
- The simulation seed is fixed (`-Seed`, default 1) so two runs of one script match.

## Workflow

1. Build Release from PowerShell into an absolute path inside this checkout (a POSIX shell mangles the backslashes):

   ```powershell
   dotnet build dream\dream.csproj -c Release "/p:BaseOutputPath=$PWD\artifacts\capture-bin\"
   ```

   The exe lands in `artifacts\capture-bin\Release\net10.0\`. Rebuild after every code or asset change: assets are
   copied into the bin at build time. If the copy fails because the exe is locked, wait for your run to end.
2. Run a capture with the helper (it launches, waits, and kills only its own process on timeout):

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\skills\capturing-dream-screenshots\scripts\capture.ps1 `
     -Name ground-noon -TimeOfDay noon -Script 'play,keys:g:3,wait:60,snap,walkto:36:40:1500,waitidle:600,snap'
   ```

   Options: `-Env KEY=VALUE[,KEY=VALUE]` for extra variables, `-Bin <dir>` (default
   `artifacts\capture-bin\Release\net10.0`), `-OutRoot` (default `artifacts\captures`), `-DataDir <dir>` (default
   `<OutRoot>\<Name>\data`, wiped first unless `-KeepData`; passed as `DREAM_DATA_DIR`; relative paths resolve against the shell's location; the wipe happens only for a folder under `-OutRoot` or one holding the `.dream-capture-data` marker this script wrote when it created it, and never for a drive root, the repo, the bin, your home folder or any ancestor of them, otherwise it refuses and asks for `-KeepData` or another folder), `-Seed <n>` (default 1;
   `DREAM_SIMULATION_SEED`), `-FromSource` (`DREAM_ASSET_ROOT=<repo>\dream`: edited JSON, atlases and shaders apply
   on the next launch with no rebuild), `-Serial` (wait for any running `dream.exe` first, the old behaviour),
   `-IdentityFile` (only when given), `-AllowDevErrors`, `-TimeoutSeconds` (300), `-WaitForIdleSeconds` (900, with
   `-Serial`). Exit codes: 0 = PNGs written, 1 = timeout or no PNG, 2 = `-Serial` wait aborted, 3 = a `dev:` step
   replied `[dev] error:` or got no reply (unless `-AllowDevErrors`), 4 = a `wear:`, `act:` or `crowd:` step failed
   (`-AllowDevErrors` does not hide it). Where several apply, the first of 1, 3, 4 is taken. Output: `<OutRoot>\<Name>\NN-<step>.png`,
   `out.log`, `err.log`; every `[hud-capture] dev` line is echoed in the summary.
3. Parallel captures: launch several with distinct `-Name` (one PowerShell job or process each); each gets its own
   world and data dir. Only a capture on a kept, shared data dir must wait for the previous one.
   Staging and time of day inside a script:
   - `dev:clear;spawn:wolf:2:3` sends `/dev clear; spawn wolf 2 3` (colons become spaces, `;` separates
     subcommands, at most 8, no commas) and waits for one reply per subcommand. Writes no PNG. Needs dev commands on
     (integrated local server) and a loopback connection.
     Example: `play,keys:g:3,dev:clear;spawn:wolf:1:3,wait:20,aimenemy,status,snap`.
   - `tod:<hours>|off` sets the client-only visual time of day (decimal hours in [0,24), e.g. `tod:21.5`); `off`
     returns to the world clock. Writes no PNG; no server change.
   - `cam:` steps place the tactical camera (isometric view), each snapping the goal and the current pose with no
     smoothing, one frame to render it, writing no PNG: `cam:yaw:<deg>` (view yaw), `cam:zoom:<metres>` (distance,
     clamped to the allowed zoom range), `cam:pan:<dx>:<dz>` (view-target offset from the player, in metres, world
     axes, clamped to the leash), `cam:free` and `cam:follow` (anchor mode), `cam:reset` (default pose on the
     player). Each logs `[hud-capture] <step>: cam target=... yaw=... dist=... offset=... mode=...`, and `status`
     logs the same `cam` part. Numbers are decimal, invariant culture. The camera never reads a capture script's
     pointer, so edge pan and wheel zoom cannot fire. With no `cam:` step the frame is the fixed default view, so
     existing scripts and golden scenes are unchanged. Order matters: `cam:reset` before a pose you want absolute,
     then `snap`. Example (panned, rotated, zoomed-out view, which also checks the war mist covers it):
     `play,keys:g:3,cam:reset,cam:yaw:135,cam:zoom:22,cam:pan:12:0,wait:10,snap,cam:reset,snap`.
4. For A/B pairs keep everything equal but one variable:
   - `-TimeOfDay noon` and `-TimeOfDay night` (also `dawn`, `dusk`, `midnight`, `HH:MM`; server-side, it moves the
     world clock forward and is saved).
   - `-Env DREAM_GROUND_SCATTER=0` (ground assets off) or `-Env DREAM_WORLD_PROPS=0` (props off).
   - `fight:` steps need `-Env DREAM_MAX_FPS=60`. Held poses need `keysnap:` (`keys:` writes no PNG).
5. Look at the PNGs (Read them). Measure when a number matters:
   `python tools/ui-assets/tests/check_look.py <png> --actor-from-log <out.log>` (A1 value tails, A3 actor contrast).

## Before you capture equipment: a picture without a window

A capture is the wrong first tool for a question of shape or colour: it needs a Release build and a window. The
picture tool (`tools/ui-assets/contracts/picture_tool.md`) draws an item, a set or a clip with the game's camera in
seconds, opens no window and may run beside anything:

```powershell
python tools/ui-assets/pictures item held.weapon.sword
python tools/ui-assets/pictures clip forward-walk --phase 0.25
```

`set`, `strip` and `compare` are in the same contract; one the tool answers with "is not there yet" has not been
built. Use a capture for what a picture cannot show: shadows,
fog, bloom, the other lights, movement in the world and the frame rate.

For the items that are still part models, `tools/ui-assets/tests/modelsheet.py` draws every model of both
equipment catalogues out of the unit meshes the engine builds, by name:

```powershell
$dump = "$env:TEMP\shapes"
$env:DREAM_SHAPE_DUMP = $dump
dotnet test dream.Tests\dream.Tests.csproj --filter "FullyQualifiedName~EveryShapeDumpsToObj" -v q --nologo
python tools\ui-assets\tests\modelsheet.py $dump armour.png armour
python tools\ui-assets\tests\shapesheet.py $dump shapes.png     # the primitives alone
```

## Showing gear, a pose and a crowd

Three capture steps change only what this client draws: no inventory, stats or network traffic. None writes a PNG,
so follow them with `snap`.

- `wear:` shows gear on the local player without owning it: visual ids joined by `+`, `set.<name>`
  (`leather`, `iron`, `plate`, `sorcerer`), `off.<visual id>` for the off hand, or `wear:off`.
  Example: `play,keys:g:3,wear:set.plate+held.weapon.sword+held.shield.kite,wait:60,snap`.
- `act:<action>[:<milliseconds>]` holds a moment of `stand`, `walk`, `run`, `sprint`, `attack`, `runattack` or of a
  skill by its key; `act:off` ends it. It needs `DREAM_NEW_FIGURE=1`.
  Example: `play,keys:g:3,act:walk:700,wait:60,snap`. **It shows nothing in the picture until moments are played**:
  the state and the log change, the figure goes on standing.
- `crowd:<n>` (0 to 8) lets n geared players walk a circle round the place where the local player stands, for the frame rate.
  Example: `play,keys:g:3,crowd:8,wait:600,snap,crowd:0`.

A step that names something unknown changes nothing, logs `[hud-capture] <wear|act|crowd> failed: <reason>` and
makes `capture.ps1` end with exit code 4, also with `-AllowDevErrors`. The summary prints all their lines under
`--- gear steps ---`.

## Looking at worn and held equipment

Name the gear with `wear:` and the pose with `act:`, as above. The gallery stays for browsing the catalogue.

Equipment is the one thing a normal capture shows badly: the shipped window puts the whole figure at
**28 x 101 px**, and a helm is then about 14 x 12. Three things together make it inspectable.

1. **To browse, turn on the gallery.** `-Env "DREAM_LOOPBACK_REMOTE_PLAYERS=1"` puts the item gallery in the
   local player's hands AND on two orbiting remote figures: every three seconds each one takes the
   next item in every slot, so the whole catalog cycles with no items, no vendor and no starter kit.
2. **Make the window tall.** Put `size:1600:1800` early in the script. The isometric camera is a
   perspective camera with a fixed vertical FOV, so the figure's pixel height scales with the window:
   1600x1800 gives about **90 x 180 px**, which is where sculpted form and surface detail can be
   judged. Judge the SHIPPED read at the default size as well - detail that only appears at 1600x1800
   is detail the player never sees.
3. **Crop the same window every time.** The camera follows the player, so at 1600x1800 the figure
   lands on the same pixels in every frame of every run: `x 712..900, y 975..1185`. A fixed crop makes
   two runs comparable, which the logged `actorbox` does not - that box is the union of the figure
   and every held and worn box, so a raised blade pulls its centre far above the feet.

A sweep that shows a good spread of the catalog, and the same at night, where torchlight on metal is
what the material response is for:

```powershell
powershell -ExecutionPolicy Bypass -File .\skills\capturing-dream-screenshots\scripts\capture.ps1 `
  -Name equip-noon -TimeOfDay noon -Env "DREAM_LOOPBACK_REMOTE_PLAYERS=1" `
  -Script 'play,keys:g:3,size:1600:1800,wait:60,snap,wait:190,snap,wait:190,snap,wait:190,snap,wait:190,snap,wait:190,snap'
```

The gallery step is chosen from the client clock, so two runs do NOT land on the same gear. Never
compare one frame to one frame; take six or more and compare the SPREAD, or measure the mean over all
frames of a run. For animation and attachment, add `-Env "...,DREAM_MAX_FPS=60"` and
`keysnap:w:25,aim:900:700,holdleft:14,snap` - that walks, then swings, and is where a piece that has
come off its bone shows up.

**What the engine will tell you that a test cannot**, learned the hard way on the sculpted-equipment
wave: whether a procedural surface pattern is above the pixel rate (below it, MSAA averages it to a
flat tone and amplitude will not save it); whether a curved shell is showing its hollow side to the
camera; and whether a piece reads as attached or as a prop floating beside the figure. All three were
invisible to every gate and obvious in the first frame.

## When a run writes no PNG

All traps look the same: no PNG, a hang to the timeout, last stdout line
`[startup] GL debug output: high and medium severity`. Read the logs before relaunching:

1. Another `dream.exe` was running on the same data dir (`-Serial` waits for any `dream.exe`); never share one.
2. `err.log`: `[startup] local server not started: World '1' is already in use` or `World '7' does not exist`.
3. `out.log`: `[session] ended: Join rejected: That character belongs to someone else` -> you used a new identity
   file against a bin whose database already has the character; reuse that bin's identity file.
4. A colon in a path you set.
5. The bin is from another checkout or is stale: rebuild in this checkout.

Do not loop relaunches on a failure; each one costs a timeout. Fix the cause shown in the logs first.
