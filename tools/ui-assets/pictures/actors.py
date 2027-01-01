"""The enemies and the villagers: posed by ClipPlayer, drawn with ArtKit's models.

An enemy is drawn from its own GLB at its size in the game: `rig_height` is the number of its model units that are
1.2 world units. A villager stands in place of the player's body.
"""
import math
from typing import NamedTuple

import numpy as np

from contracts import artkit as kit
from contracts import clip_player
from pictures import assets, draw
from pictures.errors import Missing, Usage, unknown

VILLAGERS = ("vendor", "smith", "warden")
LOOKS = ("neutral", "day", "night", "torch")
YAWS = (45.0, 225.0)
SIZES = ("real", "enlarged")
ROUGHNESS = .8                      # of every enemy, which has a base colour and no metal
CAPTION = f"base colour, roughness {ROUGHNESS:g}, no metal"


def enemy_names() -> list[str]:
    return sorted(kit.contract("clip_format")["enemies"])


def short(clip: str) -> str:
    """A clip's name without its armature's, which no file name can hold."""
    return clip.split("|")[-1]


class Enemy(NamedTuple):
    name: str
    numbers: dict                   # this enemy's entry of clip_format.json
    model: kit.EnemyModel
    rig_height: float
    groups: list                    # (vertices, faces, textures) per base colour

    def clip(self, asked: str) -> str:
        """The clip's name in the file, asked for by that name, by a gait's, or without the armature."""
        clips, gaits = self.model.clips, self.numbers["gaits"]
        if asked in clips:
            return asked
        if asked in gaits and gaits[asked]["clip"] in clips:
            return gaits[asked]["clip"]
        for name in clips:
            if short(name).lower() == asked.lower():
                return name
        raise unknown(f"clip of the {self.name}", asked, {short(name) for name in clips})

    def loops(self, clip: str) -> bool:
        """As the ClipPlayer plays it: gaits and what is no hit, bite or death go round."""
        name = short(clip).lower()
        return self._gait_speed(clip) is not None or not ("hit" in name or name in ("attack", "die", "death"))

    def _gait_speed(self, clip: str) -> float | None:
        return next((gait["speed"] for gait in self.numbers["gaits"].values() if short(gait["clip"]) == short(clip)),
                    None)

    def period(self, clip: str, speed: float | None) -> float:
        """Seconds that one pass of the clip takes at `speed`."""
        length = float(self.model.clips[clip][0][-1])
        own = self._gait_speed(clip)
        if own is None:
            return length
        low, high = self.numbers["playback"]
        return length / min(max((own if speed is None else speed) / own, low), high)

    def parts(self, joints: np.ndarray) -> list[assets.Part]:
        positions, normals = _skinned(self.model, joints)
        return [assets.Part(positions[used], normals[used], self.model.mesh.uvs[used], faces, textures, None, two_sided=True)
                for used, faces, textures in self.groups]


def _skinned(model: kit.EnemyModel, joints: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    mesh = model.mesh
    matrices = joints @ model.inverse_bind
    blended = np.einsum("vk,vkij->vij", mesh.weights.weights, matrices[mesh.weights.joints])
    positions = np.einsum("vij,vj->vi", blended[:, :3, :3], mesh.positions) + blended[:, :3, 3]
    normals = np.einsum("vij,vj->vi", blended[:, :3, :3], mesh.normals)
    return positions, normals / np.maximum(np.linalg.norm(normals, axis=1, keepdims=True), 1e-12)


def _groups(model: kit.EnemyModel) -> list:
    """The mesh cut by base colour, since a picture's part has one texture and no colour of its own."""
    surface = np.array([[[255, round(ROUGHNESS * 255), 0, 0]]], np.uint8)
    colours, owner = np.unique(model.colour, axis=0, return_inverse=True)
    groups = []
    for number, colour in enumerate(colours):
        faces = model.mesh.faces[owner.reshape(-1) == number]
        used, renumbered = np.unique(faces, return_inverse=True)
        texture = np.full((1, 1, 3), 255, np.uint8) if model.texture is None else model.texture
        base = np.round(np.clip(texture * colour, 0, 255)).astype(np.uint8)
        groups.append((used, renumbered.reshape(-1, 3), {"base": base, "surface": surface}))
    return groups


def read_enemy(sources: assets.Sources, name: str) -> Enemy:
    enemies = kit.contract("clip_format")["enemies"]
    if name not in enemies:
        raise unknown("enemy", name, enemies)
    numbers = enemies[name]
    try:
        model = kit.read_enemy(sources.shipped(f"animations/{numbers['file']}"))
    except kit.ArtError as error:
        raise Missing(f"{name}: {error}") from error
    height = float(np.ptp(_skinned(model, model.rest)[0][:, 1]))
    return Enemy(name, numbers, model, draw_height(height, numbers["size"]), _groups(model))


def draw_height(model_height: float, world_height: float) -> float:
    """The rig_height of a model of `model_height` units that stands `world_height` world units tall."""
    return 1.2 * model_height / world_height


def enemy_frames(sources, enemy: str, clip: str, count: int = 12, speed: float | None = None) -> tuple[list, float]:
    """Per frame its parts and `EnemySample.ground` (model units), then the rig_height. One pass of the clip: a
    gait's last frame is one step before its first, a clip that plays once ends on its last key."""
    it = read_enemy(sources, enemy)
    name = it.clip(clip)
    steps = count if it.loops(name) else max(count - 1, 1)
    frames = []
    for number in range(count):
        sample = clip_player.enemy_pose_at(enemy, name, number * it.period(name, speed) / steps, speed=speed)
        frames.append((it.parts(sample.joints), sample.ground))
    return frames, it.rig_height


def seconds(value: str) -> float:
    number = float(value)
    if not (math.isfinite(number) and number >= 0):
        raise Usage(f"{value}: a number from 0 on")
    return number


def arguments(command: str, parser) -> None:
    """The command's own options."""
    if command == "enemy":
        parser.add_argument("enemy")
        parser.add_argument("--clip", required=True)
        parser.add_argument("--speed", type=seconds, help="world units a second")
        parser.add_argument("--hit", help="a hit on top of the clip")
    else:
        parser.add_argument("name", metavar="villager")
        parser.add_argument("--clip", default="idle")
        parser.add_argument("--fresh", action="store_true", help="what the figure module builds now")
    parser.add_argument("--at", type=seconds, default=0.0, help="seconds into the clip")


def make_still(parts, camera, rig_height, look, yaw, size, lines, path) -> dict:
    return draw.make(draw.Job(parts, camera, rig_height, look, yaw, size, lines, path))


def _stills(name: str, moment: str, parts: list, rig_height: float, run) -> list[tuple]:
    return [(name, moment, look, yaw, size, make_still, (parts, run.camera, rig_height, look, yaw, size))
            for look in run.looks or LOOKS for yaw in run.yaws or YAWS for size in run.sizes or SIZES]


def _enemy(options, run) -> list[tuple]:
    if run.items:
        raise Usage("--wear does not apply to enemies")
    it = read_enemy(run.sources, options.enemy)
    clip = it.clip(options.clip)
    hit = None if options.hit is None else it.clip(options.hit)
    sample = clip_player.enemy_pose_at(it.name, clip, options.at, speed=options.speed, hit=hit,
                                       hit_seconds=options.at)
    moment = f"clip {short(clip)} at {options.at:.2f} s"
    if options.speed is not None:
        moment += f", {options.speed:g} m/s"
    if hit is not None:
        moment += f", hit {short(hit)}"
    return _stills(it.name, f"{moment}, {CAPTION}", it.parts(sample.joints), it.rig_height, run)


def villager_mesh(sources: assets.Sources, name: str, fresh: bool = False):
    """The villager's own asset: as it ships, or as the figure module builds it now."""
    asset = f"human-{name}"
    path = f"animations/npcs/{asset}.glb"
    if not fresh:
        try:
            data = sources.shipped(path)
        except kit.ArtError as error:
            raise Missing(f"{asset}: no model yet: {error}") from error
    else:
        try:
            data = next(output.data for output in kit.fresh("figure", asset) if output.path == path)
        except (ValueError, StopIteration, kit.ArtError) as error:
            raise Missing(f"{asset}: the figure module does not build it: {error}") from error
    return kit.read_asset(data)


def villager_parts(run, name: str, clip: str | None, at: float, fresh: bool = False) -> list[assets.Part]:
    """The villager with what --wear names, in the pose of the clip or at rest."""
    if clip is not None:
        run.sources.clip(clip)
    asset = villager_mesh(run.sources, name, fresh)
    posed = assets.pose(run.rig, run.items, clip, at)
    hidden = {region for item in run.items for region in item.facts["hides"]}
    faces = [asset.mesh.faces[first:end] for region, first, end in asset.mesh.parts if region not in hidden]
    positions, normals = kit.skin(run.rig, asset.mesh, posed.joints)
    parts = [assets.Part(positions, normals, asset.mesh.uvs, np.concatenate(faces), asset.textures, None)]
    return parts + assets.figure(run.sources, run.rig, run.items, posed, body=False)


def _villager(options, run) -> list[tuple]:
    if options.name not in VILLAGERS:
        raise unknown("villager", options.name, VILLAGERS)
    parts = villager_parts(run, options.name, options.clip, options.at, options.fresh)
    moment = f"clip {options.clip} at {options.at:.2f} s" + (", not shipped" if options.fresh else "")
    return _stills(options.name, moment, parts, run.rig.height, run)


def plan(command: str, options, run) -> list[tuple]:
    """(name, moment, look, yaw, size, make, arguments) of every picture; draws nothing."""
    return _enemy(options, run) if command == "enemy" else _villager(options, run)
