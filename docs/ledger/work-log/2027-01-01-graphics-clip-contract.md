# Work log: graphics overhaul, the clip contract names feet and landings

- Purpose: have the clip contract say which feet a clip may name and from where a gait's phase is counted, before more
  clips are written by it. Follows up `2027-01-01-graphics-foot-names.md`.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: none. The contract, the two clip readers and their tests changed; no clip did.

## What was wrong

- No file said that the feet are called `left` and `right`, and both readers took any name. The game looks up those
  two only, so a foot under another name was never down in a gait and always planted elsewhere, and nothing said why.
- `tools/ui-assets/contracts/clip_format.json` left the landings out of its phase rules. Followed to the letter, a
  change between left and right plants the wrong foot.

## What changed

- `fields/contacts` of the contract has the list `feet`, `left` and `right`, and its sentence says that nothing else
  is a foot name.
- ArtKit, when it writes and when it reads, and `HumanClipLibrary` refuse a clip that names any other foot, and give
  the name. The game logs it once and uses the clip's fallback.
- Three places in `blends` count a gait's phase from its landing, the start of the left foot's first stance:
  - `gait-reversal`: new phase = (new landing + stance share of the running gait - (old phase - old landing)) modulo 1;
  - `gait`: new phase = (new landing + old phase - old landing) modulo 1;
  - `landing-run`: `startPhase` is counted from the gait's landing. This third place was added by the Mayor's answer.
- No number in the contract changed.

## Where the rules stand

- The contract and `motion.md` section 5 now agree.
- The phase rules in C# are still to come with S11.
