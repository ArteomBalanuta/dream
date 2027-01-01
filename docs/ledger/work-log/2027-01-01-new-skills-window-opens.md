# Work log: the skills window opens in the game and skill keys cast

- Purpose: connect what the client already had for the new skills to the scene and the HUD, so a player can reach it.
- Status: on `feat/skills-window-open-and-keys`, not merged.

## What works

- `K` opens and closes the skills window. Its skills and the consumables in the bag can be dragged onto a quickbar
  slot, with the bag open or closed. A change in the bag no longer cancels a drag that came out of this window.
- A skill key goes through the client's casting, so Leap Slam and Falling Star are aimed while the key is held. With
  the same skill on two slots, the slot that was pressed holds the aim.
- `Esc` takes back one layer at a time: a held aim, then the skills window, then what it closed before.
- `F3` to the admin HUD closes the window.
- Options -> Key Bindings lists the window's key as "Skills" and shows the one that counts.
- No jump sound while a skill bars the jump.

## Not visible or not right yet

- The eight new skills still show two letters: their icons are not on the HUD sheet. The acceptance test of R091 waits
  for them and was not run.
- The acceptance tests of R089, R090, R093, R094 and R095 fail as they stand, 0 of 5. Their helper that looks for the
  window's key reads the count of drawn quads right after it has drawn probe letters itself, so a closed window reads
  as open. With one `stage.Step();` before `_quadsWhenShut` is read, in
  `dream.Tests/Acceptance/NewSkills/Support/Window/SkillsWindow.cs`, all 5 passed. That edit is not committed.
- The jump sound has no automated test of its own.

## Checked

- Automated tests only. No game window was opened, no sound was heard and no capture or golden scene was run.
- The look of the window in the game is not verified.

## For the eye

Taken by hand with `K`, since the capture script cannot press it:

- the window alone, and beside the bag and the character window, at 1280x720, 1440x1024 and 2560x1440;
- a skill and a potion on the way from the window to a tile, with the rim on the tile, and the bar afterwards;
- Options -> Key Bindings with the row "Skills", once with `K` and once with rotate left bound to `K` in the
  configuration, where it shows `L`;
- by ear: `Space` during Whirlwind makes no sound.
