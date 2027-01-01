# Work log: graphics overhaul, ArtKit basics and C# stand-ins

- Purpose: put a working art library behind the Python contracts, and stand-ins behind the C# interfaces, so
  that the first figure can be taken through every layer.
- Status: on its feature branch, to be landed on `graphics-overhaul`.
- Player-visible change: none. No shipped art, product C# code or gate changed. No window was opened and
  nothing was judged by eye.

## What exists now

- **Library:** `tools/ui-assets/artkit/`, reached through `contracts.artkit`: rig and binding, body form,
  fields and solids, plates, atlas and free-mesh unwrap, painting, item, body and clip files, the reader of the
  enemies, and the build with one process per asset. `artkit.same_art` says whether two versions of a file are
  the same art.
- **`build_all.py`:** without options it runs the old generators, then the families. `--only`, `--tables`,
  `--workers` and `--check` are new.
- **Checks:** `tests/toolkit/check_artkit.py` (end to end), one `check_artkit_<part>.py` a part, and
  `check_assets.py` (shipped art against a fresh build, no file without an owner).
- **C#:** stand-ins in `dream.Tests/Support/Figure/` and one abstract contract test class an interface in
  `dream.Tests/Rendering/Contracts/`. A real version joins by deriving the class.

## For later slices

- **Not there yet:** `coverage`, `show_through`, `stretch`, `piercing`, `clearance` and `open_edges` raise
  `NotImplementedError`, and so does `plate` with `keel`, `hem0`, `hem1`, `rim` or `rim_material`.
- **Enemy gaits:** `clip_format.json` names a `run` for the skeleton; `skeleton.glb` has only `idle`, `walk`,
  `attack` and `die`.
- **Calls:** `sheet` counts points in `rows` and `cols` and calls `at(u, v)` once with two arrays. `lame`'s share
  is the helper's weight. A held or drop mesh from `build_mesh` still has weights, which the module removes.
- **Limits:** the writers refuse base colour above .42 (byte 107) at the 99.9th percentile and drop maps over
  128 px. `surface_nets` can give an edge four faces where two surfaces pass within a cell. `tube` folds at a
  turn of more than 90 degrees in one point.
- **Unjudged:** how wear, noise, shade, `cloth` and `smooth` look on a real item.

## Measured

- **Unwrap** of a body-sized mesh (17,056 triangles, 26 groups, 512 px, gutter 4): 220 patches, 195 texels a
  unit, stretch 1.92, no halving, under 1 s.
- **Old generators,** base `53f8391f` against this branch, one process each, six at once: 180 files on each
  side, all equal byte for byte. Against `dream/` only `ui/menu/menu.png` differs, on both sides: it was
  already stale. All 30 runs took 936 s; `gen_window` 753 s and `gen_items` 695 s were the longest.
- **Gate time:** `pygates.ps1 -Group art -Throttle 4` ran 19 checks in 43 s.

## Left open

- `PersistenceWriteQueueLockRetryTests` failed now and then in full runs without a code change; the cause was
  not looked into.
