# Work log: aiming, the client's casts, the skills window and the icons

- Purpose: the client's side of the eight new skills: casting and aiming them, knowing which casts run, filling the
  quickbar from one window, and an icon for each.
- Status: on `feat/skill-casting-and-skills-window`, not merged.

## What works

- A key with any of the eight new skills starts the cast on the client and sends the request with its aim. Six cast
  along the facing on the press.
- Leap Slam and Falling Star: hold the key to aim, let go to cast; a tap casts at once. Another skill, death, leaving
  Combat mode or a closed input gate ends the aim without a cast.
- A cast that cannot start (cooldown, mana, lock, mode, place) says why at once and sends nothing.
- A copy of a cast ends when its caster dies, is gone or leaves Combat mode. A join brings the casts that run, once the
  request that calls `ApplyJoinCasts` is in.
- The skills window lists the eleven skills and, by name, the consumables in the bag, and drags any of them onto a
  quickbar slot. Its key is read only once the HUD calls the window.
- Eight icons drawn by `tools/ui-assets/skill_icons.py`, not yet on the HUD sheet.

## Not visible or not right yet

- The server still answers six of the eight with "unknown skill" (all but Dash Strike and Leap Slam). Their copy is
  taken back with that reason; nothing is spent. No default quickbar holds one.
- Nobody sees the window, the icons or the effect of its key until the HUD takes them in. Until then the bar shows two
  letters, `Esc` opens the menu (which also ends an aim) and a jump the skill bars is still heard.
- Who joins during a fight sees casts only from the next one on.
- The mark on the ground and the real looks are not built. A second client sees stand-ins.
- A leap is not checked against walls or uneven ground.
- Bolt and Mend have no icon on this branch, so the eight were compared with Cleave only.
- The acceptance test of R093 (the window names what it lists) itself first runs when S11 puts the window into the HUD.

## Checked

- Automated tests only. No game window was opened, no sound was heard and no capture or golden scene was run.
- The look of the window and the icons is not verified. Both were looked at only in software-rendered pictures, which
  lie beside the build's documents, outside the repository, in `artifacts/gc-builds/new-skills/S06/`:
  `skills-window_1280x720.png`, `skills-window_1920x1080.png` and `icon-previews/icons_sheet.png`.

## For the eye

- The skills window alone and beside the bag and character windows at 1280x720, 1440x1024 and 2560x1440.
- The eleven icons on the bar.
- A Leap Slam aimed past its range, onto a roof and into closed terrain.
- Aiming with the key held and with a short tap.
