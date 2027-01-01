# Work log: the new figure drawn completely

- Purpose: steel read as pale blue at noon, a stand-in was built inside the frame that first showed it, a villager could
  not use the new figure, and no test held that every piece reaches every pass or what the figure costs.
- Status: on `feat/figure-drawing-complete`. The new figure stays behind `DREAM_NEW_FIGURE=1`. The look is **not
  verified** in the running game.

Picture and measurement paths below are under `artifacts/gc-builds/graphics-overhaul/S10/` in the main checkout.

## What changed

- Steel: metal keeps 10 % of its own colour (was 40 %) and mirrors the sky at 1.10 (was .80). A back face of a stand-in
  no longer gets the full edge light.
- Stand-ins are built on the thread pool at scene start and uploaded behind the loading screen.
- A pass that fails to begin no longer spoils the next one. The flame point is refused to another identity.
- A villager whose model file ships is drawn with the new figure. None ships, so villagers look as before.
- Drawing enemies no longer allocates (40 bytes a frame before).
- New GL tests hold every form of piece in every pass, and marked and unmarked drops. New tests hold the draw count
  and the allocation, and time a full camp.
- After the parts were joined, one test wrapper of the pass tests lacked the two new stand-in members. Nothing else
  broke between the parts.

## Metals on spheres

Brightness: day / neutral / night / night edge / torch. These are the new numbers for section 5 of the rendering
document.

| Metal | Before | After |
| --- | --- | --- |
| steel | .685 .705 .061 .065 .346 | .544 .539 .057 .057 .285 |
| iron | .283 .288 .025 .042 .134 | .243 .247 .025 .040 .115 |
| gold | .709 .708 .028 .039 .414 | .559 .554 .028 .036 .341 |
| lacquer | .394 .394 .015 .036 .206 | .348 .353 .014 .035 .184 |

## Steel in the game (`steel.txt`, six views together)

| | p20 | median | p95 | b* |
| --- | --- | --- | --- | --- |
| before, 18 m (`base-pictures/`) | .438 | .536 | .722 | -10.6 |
| after, 18 m (`head/`) | .321 | .395 | .705 | -6.8 |
| after, 10 m (`head/`) | .317 | .399 | .707 | -6.8 |

## Skin and cloth against the noon grounds

Median luma at 18 m, and the ratio to each ground as pictured in `2027-01-01-world-look-figures.md`. The figure
pictures and the ground readings come from different scenes, so the ratios are a guide, not a measurement.

| Part | Luma | Grass .240 | Dirt .289 | Sand .294 | Stone .314 |
| --- | --- | --- | --- | --- | --- |
| skin | .376 | 1.57 | 1.30 | 1.28 | 1.20 |
| hair | .118 | 2.03 | 2.45 | 2.49 | 2.66 |
| trousers | .110 | 2.18 | 2.63 | 2.67 | 2.85 |
| boots | .132 | 1.82 | 2.19 | 2.23 | 2.38 |

At 10 m the four read .374, .116, .111 and .132.

## Cost of 8 geared players (`cost.txt`)

Debug build, RTX 4090, milliseconds. "Before" is the base's figure code, "after" the joined branch.

| Run | Visible pass | Shadows, full gear | Shadows, bare | Equipment shadows | First sight, median |
| --- | --- | --- | --- | --- | --- |
| before, first run (`cost-base/`) | .269 | .835 | .428 | .407 | 23.47 |
| before, back to back 1 (`ab-base1/`) | .394 | 2.636 | .472 | 2.164 | 28.43 |
| after, back to back 1 (`ab-head1/`) | .393 | 1.820 | .440 | 1.380 | 9.60 |
| before, back to back 2 (`ab-base2/`) | .382 | 1.597 | .386 | 1.211 | 26.83 |
| after, back to back 2 (`ab-head2/`) | .315 | 1.645 | .446 | 1.199 | 6.32 |
| after, alone (`head/`) | .309 | 1.854 | .381 | 1.473 | 4.97 |

- Drawing is inside the 1.5 ms limit in every run.
- **The limit of 1.0 ms more for equipment shadows is not settled.** The first run of the base met it; every later run,
  of the base and of the joined branch alike, missed it. The joined branch is no slower than the base when both run one
  after the other. The GL state reads of the shadow views take .015 ms, so removing them would not close the gap. Other
  work may have run on the machine.
- The first sight of a geared player is clearly shorter.

## Failure table of the figure (section 4)

| Case | Test |
| --- | --- |
| item model loading | `AnItemWithoutItsModel_IsItsStandInAndHidesNothing` |
| manifest or GLB missing | `ABrokenItemStandsAsItsPartModelAndIsLoggedOnce` |
| GLB cut short or wrong | `A_Broken_File_Fails_And_Is_Logged_Once_Per_Process` |
| upload fails | `A_Failed_Upload_Fails_The_File_And_Is_Logged_Once`, `AStandInThatFailsInThePreload_IsTheMannequin_LoggedOnce` |
| unknown id from the network | `ItemsWithoutAFileAndUnknownIds_AreStandInsAndRequestNothing` |
| stand-in not built yet | `A_Stand_In_Is_Built_At_The_First_Call_Only`, `AStandInAskedForTooEarly_IsBuiltAtOnce` |
| part model throws | `APartModelThatThrows_GivesTheBox_LoggedOnce` |
| body broken, or loading | `AFailedBody_IsTheMannequinWithTheSameGear`, `ABodyStillLoading_HidesTheWholeActorButItsGearLoads` |
| draw or begin throws | `ADrawThatThrows_StillEndsItsPass`, `ABeginThatThrows_LeavesTheNextFigureDrawable`, `ADepthBeginThatThrows_LeavesTheNextPassDrawable` |
| no shadow objects | `WithShadowsOff_NothingIsRecorded` |

## Pictures

- `comparison.png`: standing and walking, before at game distance, after at game distance and closest, and
  `artifacts/gfx-analysis/STYLE-approved.png` below.
- Plate and sword are darker and greyer than before, with the highlights kept. They are still lighter and bluer than
  the approved sheet, and the domes of the pauldrons stay pale blue. The sheet has another backdrop and light.

## To look at in the game, with `DREAM_NEW_FIGURE=1`

- Plate and sword at `tod:12`, zoomed out and fully in; the same at night and by a torch.
- A player in gear not seen before coming into view, and how long the loading screen takes.
- The frame rate in a full camp at night.

No window was opened and no golden baseline was written.
