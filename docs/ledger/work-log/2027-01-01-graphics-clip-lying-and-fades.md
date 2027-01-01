# Work log: graphics overhaul, a dying body may lie down and six fades are longer

- Purpose: have the clip contract allow the two deaths and the changes between clips that are still to ship. Follows
  up `2027-01-01-graphics-clip-contract.md`.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: none today. The contract, ArtKit, the acceptance harness and their tests changed; no clip did.

## What was wrong

- No death could lie down. `jointRange` of `tools/ui-assets/contracts/clip_format.json` allows the pelvis 20 degrees
  of flex and 10 of side, and lying on the back or front needs about 85. Both draft deaths were refused.
- Six fades were too short for the limit of 12 degrees per frame that a change of clips may add: 37 of the 232 changes
  between the draft clips were over it, the worst at 21.2.

## What changed

- The contract has the field `jointRangeExceptions`. In a clip whose name is `die-` and at least one more character,
  the pelvis may flex -90 to 90 and lean -15 to 15 to the side. Its twist and every other limit hold as before, and
  `jointRange` did not change.
- ArtKit, when it writes and when it reads, and the acceptance harness take the exception from the contract.
- Fades in `blends`, in seconds:

| Fade | Before | After |
| --- | --- | --- |
| `gait` | 0.20 | 0.25 |
| `gait-reversal` | 0.20 | 0.25 |
| `takeoff` | 0.10 | 0.18 |
| `landing` | 0.08 | 0.12 |
| `landing-run` | 0.12 | 0.16 |
| `death-in` | 0.10 | 0.18 |

## What stays

- 3 of the 232 changes between the draft clips are still over 12 degrees: `left-walk` to `back-sprint` and
  `right-walk` to `back-sprint` (13.9 each), and `jump-rise` straight to `jump-land` (12.7). No limit changed. They are
  for S11, which ships the clips.
- The game does not follow the exception yet: `HumanClipLibrary` keeps the old limit in code and refuses a lying death.
  S11 owns that file and ships the deaths, so it follows there.
