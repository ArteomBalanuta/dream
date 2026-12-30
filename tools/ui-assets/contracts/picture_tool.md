# Contract PictureTool

Makes PNG pictures and film strips of actors and items without a window. Anybody may call it at any time, many at once. It
needs no GPU and only reads the repository. The implementation is `tools/ui-assets/pictures/`.

## Command line

```
python tools/ui-assets/pictures item  <visual-id>...            [options]
python tools/ui-assets/pictures set   <set>                     [options]
python tools/ui-assets/pictures clip  <clip> --at <s>|--phase <0..1>|--strike       [options]
python tools/ui-assets/pictures strip clip <clip> [--frames 12]                     [options]
python tools/ui-assets/pictures strip transition <from> <to> [--phase 0.25] [--frames 12]  [options]
python tools/ui-assets/pictures compare <visual-id|set|enemy|villager|player|drop:<visual-id>>   [options]
python tools/ui-assets/pictures enemy <hound|skeleton|wolf> --clip <c> [--at <s>] [--speed <m/s>] [--hit <clip>]    [options]
python tools/ui-assets/pictures strip enemy <enemy> <clip> [<to>] [--speed <m/s>] [--hit <clip>] [--frames 12]      [options]
python tools/ui-assets/pictures villager <vendor|smith|warden> [--clip <c>] [--at <s>] [--fresh]    [options]
python tools/ui-assets/pictures drop  <visual-id>...            [options]
```

## Options

| Option | Meaning | Default |
|---|---|---|
| `--wear <entries>` | gear, in the entries below; not with `item` or `set`, which take `--with` for extra items | nothing |
| `--with <entries>` | extra items beside those of `item` and `set` | nothing |
| `--clip`, `--at` | pose for `item`, `set`, `compare` | rest pose |
| `--size real\|enlarged\|both` | real: 1:1 pixels at 1440x1024; enlarged: the same camera, figure 900 px high | both |
| `--distance <m>` | camera distance, 10 to 22 | 18 |
| `--yaw <deg>...` | turns of the figure | 45 and 225; strips 45 |
| `--look neutral\|day\|night\|torch\|all` | light, from `ActorLook` | all; strips neutral |
| `--alone` | an item without the body | off |
| `--allow-missing` | a known item without a new model is drawn as its stand-in: today's part model, read from the C# tables as `modelsheet.py` does, placed on the `old-*` sockets and bound as the game binds its stand-ins. The picture names each stand-in | off |
| `--out <dir>` | target folder | `artifacts/pictures/<command>-<name>/` |
| `--workers N` | processes, one per picture or frame | `min(8, cpu)` |

**Entries** of `--wear` and `--with`, as in the capture step `wear:`: `<entry>[+<entry>...]`. An entry is a visual id,
`set.<name>`, or `off.<visual id>` for the off hand. Shields go to the off hand by themselves. A single item replaces the
set's piece for its slot. Two single items for one slot are an error.

## Outputs

- `<name>.<look>.<yaw>.<size>.png` and one `pictures.json` with command, inputs and their sha256, figure size in pixels,
  and notes. Same inputs give the same pixels. A file is written beside its target and renamed into place.
- Each picture carries a label strip with id, clip, moment, look and size.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | done |
| 1 | internal error |
| 2 | wrong use or unknown name; the answer lists the nearest names |
| 3 | an asset is missing or breaks its contract |

## What a picture shows

- **Camera:** the game's: perspective, pitch 50, field of view 35 degrees, default yaw 45, looking at the eye, the figure
  1.2 world units tall. The numbers stand in `pictures/camera.json`. At 1440x1024 and 18 m one model unit is about 40 px; the
  tool does not fit the figure to the picture.
- **Pose:** from `ClipPlayer.pose_at`, with the kind each held item's manifest names, or `lantern` when its `held.grip` is
  `Hanging`, and with the main item's `held.secondHand`; `transition` gets the same. Held items go on their sockets; the main
  hand's item goes on the left one when `PoseSample.main_hand_left` says so (bows). Body regions named in a manifest are left
  out. Cloth is at rest in single moments, and the label says so.
- **Tint:** every worn or held item is shaded with `ActorLook.tint` of its manifest's `tier`; stand-ins and the old pictures
  of `compare` with the tier that `EquipmentTintCatalog.cs` names; a drop has none.
- **Transition strip:** from `ClipPlayer.transition`, so the tool has no blend of its own. It covers 0.1 s before the change
  to 0.1 s after the blend. The figure moves over a ruled ground by `PoseSample.ground`, so sliding feet are seen. Below each
  frame stands the turn the change adds.
- **Enemies:** `enemy` and `strip enemy` draw `dream/animations/enemies/<name>.glb` with ArtKit's `read_enemy` in the poses of
  `ClipPlayer.enemy_pose_at`; with a second clip the strip shows the change through `enemy_transition`. That takes no hit, so
  `<to>` together with `--hit` is wrong use (exit 2). Camera, sizes, ruled ground and labels are the same, at the enemy's size
  in the game. `--wear` does not apply. Their material is base colour with one roughness (0.8, no metal), and the caption says
  so.
- **Villagers:** `villager` draws `dream/animations/npcs/human-<name>.glb` in place of the player's body, in the poses of
  `ClipPlayer.pose_at` (default `idle`), untinted, with cloth at rest. With `--fresh` it draws what the `figure` module builds
  now, through ArtKit's `fresh`; the label then says `not shipped`.
- **Drops:** `drop` draws `<id>.drop.glb` as the game does: lying on the ground, in world units at scale 1, without a tint,
  with the same camera. `enlarged` makes its longest side 450 px. `--wear`, `--clip` and `--at` do not apply.
- **Compare:** left the committed picture of the art at commit `1fbfac0d` from `pictures/before/`, right the new one, same camera and size. An item or set
  is shown with its old part models, the player and villagers with their old rigid models, an enemy with the strips of its
  gaits. `before/drops.json` names the category and scale of each old drop.

## What a picture is not

No cast shadows, clouds, fog, bloom or other lights. A picture may refuse an asset, never approve it: it proves neither a
frame rate nor the final look in the game.
