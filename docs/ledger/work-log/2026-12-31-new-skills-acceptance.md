# Work log: acceptance tests for the new skills

- Purpose: measure each of the 130 requirements of the new skills from outside, before the skills are built.
- Status: on `feat/new-skills-s02-test-kit`, not merged.

## What landed

- One class per requirement in `dream.Tests/Acceptance/NewSkills/`, and their helpers in `Support/`.
- `NewSkillsRosterTests` is not skipped: it pins the 130 ids, each class's name and mark, and which classes run alone.
- No file under `dream/` or `tools/` changed. R006, R007, R030 and R124 to R128 are out of scope and have no test.

## How to run

The tests are skipped unless `DREAM_ACCEPTANCE=1`. Run them through the gate:

```bash
DREAM_ACCEPTANCE=1 $G test-files dream.Tests/Acceptance/NewSkills/R*.cs
```

The gate takes no test filter. To see which tests one id has:

```bash
DREAM_ACCEPTANCE=1 dotnet vstest dream.Tests/bin/Debug/net10.0/dream.Tests.dll --ListTests "--TestCaseFilter:NewSkills=R023"
```

## Checked

- The whole folder in one run: 172 tests, 34 passed, 138 failed, 3 min 34 s, no hang and no crash. Every failure
  message begins with its id. By id: 17 green, 113 red. The other passing tests try a measure on made-up data, or are
  parts of an id that is red.
- R023, R047, R089 and R010, each file alone: red as in the whole run. The filter listed only that id's tests for each.
- After the whole run the tree was clean and no temporary folder of it was left.
- No game window was opened and no capture or golden scene was run. No look or sound is verified.
- S03 had not landed on `new-skills`, so the folder was not built on a merge with it.

## 1. Red and green at the base

Base `5139049e`.

### Green (17)

| Ids | Why they are green already |
| --- | --- |
| R002, R130 | Cleave, Bolt and Mend have the rows and results of the base |
| R004 | The shipped rows of the eight lie near the range of the old three |
| R045 | Cleave reads its marks from the content and they give the window of the base |
| R054 | The server and the client already correct a body that moves faster than it may. The cases after a leap or dash push a standing body until the casts are accepted |
| R069, R070 | No message differs from protocol 23, and another number is refused. R069 can only fail while the number is 23 |
| R090 | Clicks on a quickbar tile with the inventory open already put any consumable on any slot |
| R096, R097, R141 | Stored, default and new-skill quickbars load as they are |
| R108, R109 | A character and a world written at the base load |
| R110 | No database migration lies above version 18 |
| R107 | The art stays inside its limits |
| R121 | This system's own commits change no file of `graphics-overhaul` |
| R123 | This system's own commits add no second pool, renderer or light list |

### Red (113)

| What is missing | Ids |
| --- | --- |
| The server refuses the casts as unknown skills | R001 R003 R005 R010 R011 R014 R015 R016 R017 R018 R019 R021 R022 R023 R024 R028 R029 R032 R033 R034 R035 R036 R037 R038 R039 R040 R041 R042 R043 R044 R046 R047 R048 R049 R050 R051 R052 R053 R055 R056 R057 R058 R059 R060 R061 R062 R063 R064 R065 R066 R067 R068 R077 R078 R079 R080 R081 R082 R083 R084 R086 R087 R104 R105 R106 R115 R117 R118 R119 R122 R129 R131 R132 R133 R134 R135 R136 R137 R138 R139 R140 R142 |
| There is no `dream/animations/actions.json` | R008 R009 R013 R020 R025 R026 R031 R072 R073 R074 R075 R076 R120 |
| The game shows no aim preview | R027 R101 R102 R103 |
| No key opens a skills window | R089 R091 R093 R094 R095 |
| No icon ships for the eight | R012 R098 R099 |
| No sound ships beyond those of the base | R088 |
| The messages have no new fields | R071 |
| No test outside the folder covers the subject | R111 R112 R113 R114 |

## 2. What the Mayor judges

| Ids | Look at or measure |
| --- | --- |
| R004 | Whether cost, cooldown and damage feel in line with the old three |
| R063, R064 | Whether the refusal texts read well |
| R071, R111 to R115, R117 | Whether the slices' own tests are thorough. The search for them reads their text and is lenient |
| R005 | The effects against `STYLE.md` and `STYLE-approved.png` |
| R008, R009, R013, R020, R031 | Film strip of each clip |
| R074, R075 | Film strips with every kind of weapon and bare hands |
| R076 | Whether further kinds of weapon need a clip variant |
| R018, R022, R058, R066, R068 | Clip: leap and dash, the blend out of an ended cast, what a second client sees |
| R119, R129 | Clip: whether the nearest clip stands in, and the strike by eye |
| R025, R026 | Picture of the arrows and of what flies without a bow; the draw and throw in the clips |
| R010, R011, R086 | Each effect and each cast and impact sound |
| R067 | Which effect a second client sees |
| R087, R088 | War Cry's two sounds, and the new sounds by ear |
| R012, R098, R099 | Picture of the icons |
| R091, R093 | Picture of the skills window |
| R027, R101, R102, R103, R136 | Picture of the ground marks: possible, shortened, blocked, and as another player sees them |
| R028 | Picture of the burning star |
| R033, R137 | Picture of the War Cry aura |
| R044 | Clip and effect in play after a mark is changed |
| R052, R053 | Play with 120 ms of delay |
| R078, R079, R080 | Night picture; a fight with many casting; a picture with reduced effects |
| R081 | Clip of a hit target flashing |
| R082, R083 | Clip of the three heavy impacts |
| R084 | Picture of the ground after an impact |
| R122 | Picture of each effect |
| R104 | Frame rate on the development machine with 25 casting |
| R106 | The draw call measurement |

Generators that the tests do not run, as they take minutes. For R088 and R098, run each on a temporary copy, twice,
and compare the output:

```bash
python tools/ui-assets/gen_hud.py
python tools/ui-assets/gen_window.py
python -I tools/audio/build_all.py --out <temporary folder>
```

The last one covers `sfx_wolf`.

## 3. Red until work of a neighbour is on the branch

### `graphics-overhaul`

| Ids | Waiting slice |
| --- | --- |
| R058, R066, R068, R072 | S08 |
| R073, R076, R120 | S08 (stand-in clips can turn R073 and R120 green), S09 |
| R008, R009, R013, R020, R026, R031, R074, R075 | S09 |
| R025 | S09; its arrows also S10 |
| R106 | The new figure. A fully geared player takes 102 draw calls today against 25, and no covering slice changes that |

R121 is green now and stays a check on S08 and S09.

### `world-look`

| Ids | Waiting slice |
| --- | --- |
| R027, R028, R041, R101, R102, R103, R136 | S10 (marks on the ground) |
| R033, R137, R138 | S10 (the aura) |
| R078, R084 | S10 (light and ground traces) |
| R080 | S10, and `LookSettings` |
| R081 | S10 |
| R082 | S10 (the push) |
| R088 | S10 |
| R087 | S10, unless the stand-in sounds of S07 give two |
| R012, R089, R091, R093, R094, R095, R099 | S11 |
| R098 | S06 and S11 |

R005, R077 and R079 can turn green with the stand-ins of S07 and have to be judged again with the looks of S10. The same
holds for R010, R011, R086 and R122. R140 passes with S04 to S07 while `LookSettings` is absent, and is measured again
with S10 once it is there.

## 4. Tests that need more than their covering slices bring

| Ids | Need |
| --- | --- |
| R016, R017 | Only S05 covers them, and they cast skills that the server takes with S04 |
| R036 | S03 and S05 cover it, and it casts all eight (S04) |
| R039 | A field for a target point in the cast request (S03) |
| R041 | Only S06 covers it; the server has to accept the casts (S04), and the mark at the farthest place is one of those S10 draws on the ground |
| R010, R058, R066, R067, R068 | The server has to cast the eight (S04) |
| R033, R137 | The strengthening of War Cry (S04) |
| R027, R101, R102, R103 | The server rules of the casts and refusals (S04) and of the leap (S05) |
| R028, R136 | S04, and the client's list of running casts (S03 or S06) |
| R025, R026 | The server has to accept Multishot (S04). Only S09 covers R026, and S10 draws the flight |
| R119, R122, R129 | The server has to accept all eight (S04) |
| R081 | No slice's `done` names a hit flash, unless one of RQ-effects-1 to 4 is it |
| R080 | A member of `LookSettings` for shake, flashes or reduced effects that the game's settings hold |
| R089, R091, R093, R094, R095 | A window drawn in the HUD with its fonts, opened by a key that is free at the base, showing six skills or more without scrolling, and a row about skills in the list of controls |

## Known limits

- Some tests prove less than their requirement says:
  - R136 checks that only the caster sees the mark while aiming as "nothing is sent while the key is held".
  - R133 tries a block 3 m above the place, none near the free height of 6 m.
  - R044 moves the marks and watches hits, movement and effect; it measures no clip.
  - R076 checks the table of clips, not what the running game plays.
  - R058 tries no disconnect: a player who disconnects is gone from the scene at once, so no figure is left to observe.
  - R105 lets up to 7 frames of a cast, or of a time of aiming, allocate more than a frame without one, so a rare
    periodic allocation passes. It also takes a refused measurement again, so one that refuses only now and then passes.
  - R105 is to be judged in a run of its own: beside other runs the scene may not hold still, and the test then says so.
  - On a slow machine R105 stops retrying after a time limit, so a late skill may get fewer tries than an early one.
- No test of a red requirement has been green against a real skill. A bar may prove too tight or too loose when the
  slices land.
- The gate ends a run in which no test finishes for 75 s. The shared scenes of R005, R011, R086 and the cost tests get
  longer once casts are accepted, and may reach that on a loaded machine.
- A gap no test demands: Cleave's clip and blade trail on the client still read the `MeleeArcSwing` constants, so
  changed marks move its hits only.
- A merge of `graphics-overhaul`, `world-look` or `master` into this branch has to keep git's own merge subject: R107,
  R121 and R123 tell this system's commits from a neighbour's by it.
