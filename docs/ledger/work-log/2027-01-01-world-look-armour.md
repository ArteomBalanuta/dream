# Work log: armour stands out from the ground by day

- Purpose: at noon a player in armour sank into the ground. The light by day was chosen by the paint of the bare body,
  and worn pieces took that light too. No test saw it, because the player in the picture test wore nothing.
- Status: on `feat/armour-stands-out-by-day`, not merged.

## What changed

- The light of a player, local or remote, is chosen by the paint of what is seen of the body and the worn pieces
  (`DressedPaint`). Held items and the companion do not count.
- `FigureLight.DarkerThanEveryGround` is .1837 (was .178). It is .184 rounded down, so that 1.2 times it stays below the
  shipped grass (.22052). Every shipped enemy keeps the light it had.
- The picture test of R015 looks at the bare player and the leather, iron, plate and sorcerer's sets on all four grounds.
  Each dressed pair is the mean of eight pictures, three frames apart, on the scene's fixed frame time. A single picture
  moves by up to .06 with the flicker of the torch.

## What is still open

Five pairs miss 1.2. R015 names each with a floor: the measured ratio less the spread between runs. A named pair that
reaches 1.2 turns the test red until it is taken off the list.

| Pair | Ratio | Floor |
| --- | --- | --- |
| sorcerer on grass | 1.097 | 1.09 |
| plate on stone | 1.153 | 1.14 |
| iron on dirt | 1.104 | 1.09 |
| iron on sand | 1.056 | 1.05 |
| iron on stone | 1.060 | 1.05 |

- New armour sets have to pass these five by the colour of the steel itself.
- Iron keeps its light because it needs it on grass, the most common ground. No single light frees iron on all four.
  Sorcerer on grass and plate on stone miss with the light off as well.
- Leather on grass was expected to be below 1.2 under the old light and is not, as a mean of eight pictures: it reads
  1.251 under the old light and 1.530 under the new one. The earlier 1.19 was a single picture inside the flicker. So the
  repair is for iron, plate and the sorcerer's set, and leather gains distance. This was accepted as it is.
- An earlier review of the scene read 1.29 for leather on stone with the light off. This work read 1.85 at first, and the
  tables below read 1.97 with the torch and 1.86 without. Why the first reading differs is not explained.

## R015 as it stands

Three runs, all passing. The named pairs read the same to three decimals. The least of the other pairs is plate on dirt,
1.223 to 1.224. The widest difference between these runs is .008 (leather on stone).

## Both tables

How they were measured: the scene of R015 at 12:00, one open spot per ground, with a temporary test that is not part of
the repository. `Patch` is the patch of the figure and the ground samples of R015, the mean of six instants, as
figure/ground and the ratio. `off` is without the light for figures and `shipped` is with it, in the same pose and flame.
`Whole` is the mean brightness of every pixel of the figure, and its ratio to the ground; the figure is what changes when
its light is turned far up. `Above .80` is the share of those pixels, at one instant.

Because of six instants instead of eight pictures, the ratios differ a little from those of R015.

### As R015 has it, torch lit

| Set | Ground | Patch, off | Patch, shipped | Whole, off | Whole, shipped | Above .80 %, off | Above .80 %, shipped |
| --- | --- | --- | --- | --- | --- | --- | --- |
| bare | Grass | .384/.237 1.62 | .416/.237 1.75 | .310 1.31 | .351 1.48 | 0.1 | 1.2 |
| leather | Grass | .155/.244 1.57 | .155/.244 1.57 | .173 1.41 | .173 1.41 | 0.0 | 0.0 |
| iron | Grass | .219/.236 1.08 | .305/.236 1.29 | .205 1.15 | .316 1.34 | 0.1 | 3.9 |
| plate | Grass | .302/.242 1.25 | .349/.242 1.44 | .234 1.04 | .313 1.29 | 0.0 | 4.2 |
| sorcerer | Grass | .217/.236 1.09 | .217/.236 1.09 | .189 1.25 | .189 1.25 | 0.0 | 0.0 |
| bare | Dirt | .383/.282 1.36 | .415/.282 1.47 | .311 1.10 | .353 1.25 | 0.2 | 1.6 |
| leather | Dirt | .155/.285 1.84 | .155/.285 1.84 | .176 1.61 | .176 1.61 | 0.0 | 0.0 |
| iron | Dirt | .226/.277 1.23 | .308/.277 1.11 | .211 1.31 | .320 1.15 | 0.2 | 4.4 |
| plate | Dirt | .299/.282 1.06 | .346/.282 1.23 | .233 1.21 | .311 1.11 | 0.0 | 4.2 |
| sorcerer | Dirt | .222/.278 1.25 | .222/.278 1.25 | .189 1.47 | .189 1.47 | 0.0 | 0.0 |
| bare | Sand | .378/.279 1.36 | .410/.279 1.47 | .312 1.12 | .352 1.26 | 0.0 | 0.8 |
| leather | Sand | .153/.275 1.80 | .153/.275 1.80 | .167 1.65 | .167 1.65 | 0.0 | 0.0 |
| iron | Sand | .216/.274 1.27 | .297/.274 1.08 | .199 1.38 | .308 1.12 | 0.1 | 3.8 |
| plate | Sand | .311/.276 1.13 | .360/.276 1.31 | .220 1.25 | .299 1.08 | 0.0 | 3.8 |
| sorcerer | Sand | .219/.278 1.27 | .219/.278 1.27 | .184 1.52 | .184 1.52 | 0.0 | 0.0 |
| bare | Stone | .381/.311 1.23 | .413/.311 1.33 | .320 1.03 | .361 1.16 | 0.1 | 1.3 |
| leather | Stone | .157/.310 1.97 | .157/.310 1.97 | .176 1.76 | .176 1.76 | 0.0 | 0.0 |
| iron | Stone | .217/.316 1.46 | .297/.316 1.06 | .209 1.51 | .320 1.01 | 0.1 | 4.1 |
| plate | Stone | .317/.314 1.01 | .366/.314 1.17 | .232 1.35 | .311 1.01 | 0.0 | 4.3 |
| sorcerer | Stone | .220/.318 1.45 | .220/.318 1.45 | .190 1.67 | .190 1.67 | 0.0 | 0.0 |

### Without torch, cast shadows and scatter

| Set | Ground | Patch, off | Patch, shipped | Whole, off | Whole, shipped | Above .80 %, off | Above .80 %, shipped |
| --- | --- | --- | --- | --- | --- | --- | --- |
| bare | Grass | .369/.208 1.77 | .400/.208 1.92 | .294 1.41 | .335 1.61 | 0.0 | 0.9 |
| leather | Grass | .152/.208 1.37 | .152/.208 1.37 | .168 1.24 | .168 1.24 | 0.0 | 0.0 |
| iron | Grass | .210/.207 1.01 | .294/.207 1.42 | .199 1.04 | .310 1.49 | 0.1 | 3.7 |
| plate | Grass | .296/.207 1.43 | .343/.207 1.66 | .223 1.07 | .302 1.46 | 0.0 | 3.9 |
| sorcerer | Grass | .208/.208 1.00 | .208/.208 1.00 | .181 1.15 | .181 1.15 | 0.0 | 0.0 |
| bare | Dirt | .365/.245 1.49 | .397/.245 1.62 | .292 1.19 | .334 1.36 | 0.0 | 1.4 |
| leather | Dirt | .152/.245 1.61 | .152/.245 1.61 | .166 1.47 | .166 1.47 | 0.0 | 0.0 |
| iron | Dirt | .213/.245 1.15 | .296/.245 1.21 | .200 1.22 | .311 1.27 | 0.1 | 3.9 |
| plate | Dirt | .286/.245 1.17 | .333/.245 1.36 | .222 1.10 | .301 1.23 | 0.0 | 3.6 |
| sorcerer | Dirt | .208/.245 1.18 | .208/.245 1.18 | .181 1.36 | .181 1.36 | 0.0 | 0.0 |
| bare | Sand | .358/.245 1.46 | .390/.245 1.59 | .285 1.17 | .327 1.33 | 0.0 | 1.2 |
| leather | Sand | .147/.245 1.67 | .147/.245 1.67 | .164 1.50 | .164 1.50 | 0.0 | 0.0 |
| iron | Sand | .218/.246 1.12 | .298/.246 1.22 | .198 1.24 | .309 1.26 | 0.2 | 3.8 |
| plate | Sand | .289/.246 1.18 | .338/.246 1.37 | .218 1.13 | .298 1.21 | 0.0 | 3.5 |
| sorcerer | Sand | .213/.246 1.16 | .213/.246 1.16 | .176 1.40 | .176 1.40 | 0.0 | 0.0 |
| bare | Stone | .371/.282 1.32 | .403/.282 1.43 | .294 1.04 | .335 1.19 | 0.0 | 1.1 |
| leather | Stone | .152/.282 1.86 | .152/.282 1.86 | .168 1.67 | .168 1.67 | 0.0 | 0.0 |
| iron | Stone | .212/.282 1.33 | .294/.282 1.04 | .201 1.40 | .312 1.11 | 0.1 | 3.8 |
| plate | Stone | .296/.282 1.05 | .346/.282 1.23 | .221 1.28 | .300 1.07 | 0.0 | 3.7 |
| sorcerer | Stone | .218/.282 1.29 | .218/.282 1.29 | .181 1.56 | .181 1.56 | 0.0 | 0.0 |

## Not checked

- No look was verified by eye. To look at: each set on all four grounds at `tod:12`.
- Remote players are covered by tests on the source only. Frame time was not measured.
