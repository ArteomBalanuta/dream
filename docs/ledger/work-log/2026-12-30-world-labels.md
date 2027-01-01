# Work log: clear name plates, combat numbers and loot labels

- Purpose: text drawn over the world hid the fight. Plates, numbers and loot labels now leave the figures visible.
- Status: on `feat/world-labels`, not merged.

## What landed

- Enemies show a health bar with a catch-up trail only when damaged, hovered or attacked, and name and level only when
  hovered or attacked. No `hp/max` on plates. Plates are coloured by relation and overlap moves them up.
- Combat numbers rise one figure height at any zoom and window size, fade over the second half of their life, and
  criticals stay larger. Own heals show `+n`, own attacks on nothing show `Miss`.
- Loot labels are one line, "[E] Pick up" is only on the item E takes, and a labelled item opens no hover panel.

## Not covered

- Potion healing is not shown: no message carries the amount. An exact number needs a protocol change.

## Checked

- Unit tests, including the draw budgets with 24 plates and labels and 12 numbers.
- Not in a running game. Captures to look at: `enemies3-noon`, `feel-fight`, `feel-drops`, `feel-drops-close`.
  `wolf-staged` is expected to change; `spawn-noon` and `spawn-night` only where labels overlap.
