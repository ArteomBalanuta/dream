# Work log: graphics overhaul, transitions read the feet of the shipped clips

- Purpose: make the clip player's gait changes right for clips whose feet are named as the shipped ones are.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: none. Only the Python clip player (`tools/ui-assets/clips/play.py`) and its checks changed;
  no shipped file and nothing in the game does.

## What was wrong

- The player knew the feet as `foot-l` and `foot-r`. The shipped clips, `gaitlib.py`, `measure.py` and the game call
  them `left` and `right`. A reversal out of a shipped gait failed with `KeyError: 'foot-l'`, and a mirrored clip kept
  its contacts on the unmirrored side.
- The two phase rules took no account of where a gait's left foot lands. A right strafe is a left one mirrored on
  loading, so it lands half a stride later, and a change to or from it planted the wrong foot.
- The checks passed all the same, because their made-up clips used `foot-l` and `foot-r`.

## What changed

- Mirroring swaps the contacts of `left` and `right`. Joint names still swap by `-l` and `-r`.
- A gait's phase counts from its own landing, the start of the first stance of its left foot:
  - reversal (over 100 degrees): new phase = (new landing + stance share of the running gait - (old phase - old
    landing)) modulo 1;
  - any other change of gait: new phase = (new landing + old phase - old landing) modulo 1, and both gaits keep that
    distance during the fade.
- A gait whose left foot is not named or never stands is refused with `ValueError` in every change between gaits.
- The made-up clips of `check_play.py` and `check_artkit_clips.py` name their feet `left` and `right`.

Forward, back and left land at phase 0, so changes among them come out at the same phases as before.

## Feet that stand or swing alike

Measured on walks made by `gaitlib.gait` with directions 0, 180 and 90, the last one mirrored, with its contacts
swapped, as the right strafe. The switch is made at 16 phases and both feet are compared, so 32 is all of them.

| Change | Rule without the landings | Counted from each landing |
| --- | --- | --- |
| forward to back, and back | 32 of 32 | 32 of 32 |
| left to right, and back | 12 of 32 | 32 of 32 |
| forward or back to left, and back | 32 of 32 | 32 of 32 |
| forward or back to right, and back | 12 of 32 | 32 of 32 |

The tuned strafes (S11) are not made yet. They will differ from these walks in the distance covered, not in the half
cycle by which a mirrored gait lands later.

## Where the rules stand

- `motion.md` section 5 has the corrected rules. It goes before the sentence on `gait-reversal` in
  `tools/ui-assets/contracts/clip_format.json`, which leaves the landings out.
- That contract file is locked while other parts of the overhaul are built, and is not touched here. A small fix after
  checkpoint 3 corrects the sentence.
- Left for the C# side (S11): the same two rules, and the phase 0.02 of a landing on the run counted from the gait's
  landing.
