# Work log: graphics overhaul, the forge that builds the new enemies

- Purpose: let the accepted enemy drafts be rebuilt, changed and checked from readable code in the repository.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: none. No shipped model or clip changes, and the normal art build does not run the forge.
- Nobody has seen these enemies in the game.

## What it makes, and from what

`python tools/ui-assets/enemies build --out DIR --hound FILE --skeleton FILE --wolf FILE` makes:

- `hound.glb`, `hound-looks.glb`, `skeleton.glb`, `skeleton-looks.glb`, `greywolf.glb`, `direwolf.glb` and
  `ashen-prowler.glb`;
- under `clips/`: `hound-die.glb`, `hound-gallop.glb`, `skeleton-die.glb`, `greywolf-death.glb`,
  `direwolf-death.glb` and `prowler-death.glb`.

The inputs are the clip files of the hound, the skeleton and the wolves (`hound-draft.glb`, `skeleton-draft.glb` and
`wolf-gaits.glb` of the drafts). They are not in the repository. Joints, their names and the rest pose come from
them, never from a shipped model. `list` prints the models and `example --out DIR` builds the made-up enemy that the
checks use.

## ArtKit, and what the forge keeps of its own

Used from `contracts.artkit`: `surface_nets`, `gradient`, `occlusion` and `ArtError`. The checks also use `raster`,
and the command reads its inputs with `artkit.store.read_file`.

Kept, because ArtKit's of the like name does something else and using it would change the accepted models:

| Forge | Why not ArtKit's |
| --- | --- |
| `curve` (`_form.py`) | interpolates another way |
| `Flesh.cone` (`_form.py`) | can be flattened |
| `tube`, `sheet` (`_form.py`) | ArtKit's return charts of its own atlas |
| `rigid` (`_form.py`) | gives the shares of many points; ArtKit's takes only a joint's name |
| `assemble` (`_atlas.py`), in place of `unwrap` | ArtKit's works on its own charts and meshes |
| the random numbers of the models | other seeds and another order of use |
| GLB reading and writing (`_rig.py`, `_atlas.py`) | ArtKit's are for the human rig, and its enemy reader wants one skin, which the wolf clip file lacks |

## Comparison with the drafts

A full build gave all 13 files byte for byte equal to their drafts, and two full builds gave the same bytes. Measured
on one machine with its numpy.

## Checks

`tools/ui-assets/tests/enemies/` judges finished files: closed edges, weights, one skin, textures, size and triangle
limits, whole looks, depth below the ground and points seen at night. In the gate it builds only the made-up enemy
(7 s). `check_models.py --full` with the three clip files builds and judges all seven (about 6 minutes).

`check_sources.py` does not scan `tools/ui-assets/enemies/` yet.
