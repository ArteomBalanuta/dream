# Work log: a mixed outfit stands out from the ground by day

- Purpose: at noon a player in a partly worn, mixed or cloaked outfit sank into the ground. The light by day was chosen by
  the mean paint of the whole figure and jumps on at a limit, and full leather lies just below it. One missing or brighter
  piece lit the dark vest up to the brightness of the grass.
- Status: on `fix/mixed-outfit-stands-out-by-day`, not merged.

## What changed

- The chest decides first whether a dressed player gets a light by day (`DressedPaint`). A dark chest piece (vest,
  hauberk, regalia) gets none, and so does any chest piece under a cloak. Otherwise the light follows the mean of the
  dressed figure; with a chest piece that mean counts as .247 at most, and a mean below the limit counts as one on it.
- R015 has a second picture test with eleven mixed outfits on all four grounds, in a stage run of its own. Each outfit
  is read from eight pictures 15 frames apart. Two seconds hold a sway of the cloak and a gust of the torch; over 0.4 s
  the same pair fell on either side of 1.2. The bare player and the four full sets are read as before.

## What is lost

- **Plate with the travel cloak loses grass: 1.26 before, 1.04 after.** It passed 1.2 before this change.
- **Iron loses grass.** It lost its light, which keeps it apart from dirt, sand and stone instead. It read 1.29 on grass
  in the earlier armour table and reads 1.07 now.

## Named pairs

These nine miss 1.2. R015 names each with a floor, and a named pair that reaches 1.2 turns the test red until it is taken
off the list. Every other pair keeps 1.2. Iron on dirt, sand and stone left the list.

`Least` is the lowest mean of eight pictures over every starting moment in 120 pictures taken three frames apart, on a
prototype of the same rule; the floor is that value rounded down. The first three are read over 0.4 s, as R015 reads the
full sets, the others over two seconds. `Table` is the shipped ratio below, from one starting moment.

| Pair | Floor | Least | Table |
| --- | --- | --- | --- |
| iron on grass | 1.02 | 1.025 | 1.07 |
| sorcerer on grass | 1.06 | 1.067 | not in it |
| plate on stone | 1.12 | 1.127 | not in it |
| the hauberk alone on grass | 1.07 | 1.072 | 1.09 |
| the regalia alone on grass | 1.07 | 1.080 | 1.09 |
| the cuirass alone on stone | 1.13 | 1.140 | 1.15 |
| plate with the travel cloak on grass | 1.02 | 1.024 | 1.04 |
| plate with the travel cloak on dirt | 1.14 | 1.143 | 1.15 |
| plate with the travel cloak on sand | 1.09 | 1.092 | 1.10 |

## The table

Measured on the finished code with the scene of R015 at 12:00, one open spot per ground, by a temporary test that is not
part of the repository. Iron and the eleven outfits, eight pictures 15 frames apart, each picture once with the light for
figures off and once as shipped, in the same pose and flame. A cell is the ratio of figure to ground: off / shipped.
Only the cuirass alone gets a light among these, so every other cell reads the same twice.

| Outfit | Grass | Dirt | Sand | Stone |
| --- | --- | --- | --- | --- |
| iron | 1.07 / 1.07 | 1.28 / 1.28 | 1.29 / 1.29 | 1.40 / 1.40 |
| the leather vest alone | 1.55 / 1.55 | 1.84 / 1.84 | 1.83 / 1.83 | 2.02 / 2.02 |
| the leather vest and cap | 1.53 / 1.53 | 1.85 / 1.85 | 1.86 / 1.86 | 2.01 / 2.01 |
| leather without the cap | 1.54 / 1.54 | 1.83 / 1.83 | 1.84 / 1.84 | 2.01 / 2.01 |
| leather with the iron helm | 1.52 / 1.52 | 1.82 / 1.82 | 1.84 / 1.84 | 2.01 / 2.01 |
| leather with iron gauntlets | 1.55 / 1.55 | 1.83 / 1.83 | 1.84 / 1.84 | 2.02 / 2.02 |
| leather with the travel cloak | 1.53 / 1.53 | 1.82 / 1.82 | 1.84 / 1.84 | 2.00 / 2.00 |
| the hauberk alone | 1.09 / 1.09 | 1.28 / 1.28 | 1.29 / 1.29 | 1.43 / 1.43 |
| the regalia alone | 1.09 / 1.09 | 1.30 / 1.30 | 1.30 / 1.30 | 1.41 / 1.41 |
| the cuirass alone | 1.28 / 1.47 | 1.07 / 1.24 | 1.08 / 1.25 | 1.01 / 1.15 |
| plate with the travel cloak | 1.04 / 1.04 | 1.15 / 1.15 | 1.10 / 1.10 | 1.23 / 1.23 |
| plate with the grave mantle | 1.23 / 1.23 | 1.49 / 1.49 | 1.46 / 1.46 | 1.58 / 1.58 |

R015 and R016 passed three times in a row on the finished code (5 of 5 tests each time).

## What is still open

- A bare chest under a cloak still sinks into some grounds. The rule does not cover it.
- Other facings of the player than the one the stage shows were not measured.
- Remote players take the same code path but were not measured. Frame time was not measured.
- No look was verified by eye. To look at, at `tod:12` on all four grounds: leather without the cap, leather with the
  travel cloak, and iron.
