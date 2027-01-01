"""What a picture is made of, read from the repository; every file read is noted with its sha256.

The body and the items are checked here, before anything is drawn, so a run that cannot finish makes no picture.
"""
import hashlib
import json
import math
import re
from pathlib import Path
from typing import NamedTuple

import numpy as np

import artkit
from contracts import artkit as kit
from contracts import clip_player
from pictures.errors import Missing, Usage, unknown

TOOLS = Path(__file__).resolve().parents[1]
REPO = TOOLS.parents[1]
BODY = "animations/players/human.glb"
HANDS = ("MainHand", "OffHand")
GRIPS = ("Hand", "Shield", "Hanging")


class Part(NamedTuple):
    """One mesh of the figure, posed, in rig space."""
    positions: np.ndarray
    normals: np.ndarray
    uvs: np.ndarray
    faces: np.ndarray
    textures: dict
    tier: str | None


class Pose(NamedTuple):
    joints: np.ndarray
    main_hand_left: bool


class Item(NamedTuple):
    name: str
    facts: dict
    asset: object


class Clip(NamedTuple):
    length: float
    strike: float | None


class Sources:
    """The files of one run. `inputs` maps the path in the repository to the sha256 of the bytes used."""

    def __init__(self) -> None:
        self.inputs: dict[str, str] = {}

    def _note(self, path: str, data: bytes) -> bytes:
        self.inputs[path] = hashlib.sha256(data).hexdigest()
        return data

    def tool_json(self, name: str) -> dict:
        data = self._note(f"tools/ui-assets/{name}", (TOOLS / name).read_bytes())
        return json.loads(data.decode("utf-8"))

    def shipped(self, path: str) -> bytes:
        return self._note(f"dream/{path}", kit.shipped(path))

    def asset(self, path: str, kind: str):
        data = self.shipped(path)
        asset = kit.read_asset(data)
        found = artkit.glb.parse(data).doc["asset"]["extras"]["dreamActor"]["kind"]
        if found != kind:
            raise Missing(f"dream/{path}: a {found} file where a {kind} file belongs")
        return asset

    # items ---------------------------------------------------------------------------------

    def _known_items(self) -> set[str]:
        """The ids the game or the equipment modules know."""
        content = REPO / "dream" / "config" / "content" / "items.json"
        try:
            listed = json.loads(content.read_text(encoding="utf-8"))["items"]
            names = {item["visualId"] for item in listed if item.get("visualId")}
        except (OSError, ValueError, KeyError, TypeError) as error:
            raise Missing(f"dream/config/content/items.json: {error}") from error
        modules = (TOOLS / "equipment").glob("*.py")
        return names | {path.stem for path in modules if not path.stem.startswith("_")}

    def item(self, name: str) -> Item:
        contract = self.tool_json("contracts/item_manifest.json")
        path = f"animations/equipment/{name}"
        if not re.fullmatch(contract["fields"]["id"]["pattern"], name):
            raise unknown("item", name, self._known_items())
        try:
            text = self.shipped(f"{path}.json")
        except kit.ArtError as error:
            known = self._known_items()
            if name not in known:
                raise unknown("item", name, known) from error
            raise Missing(f"{name}: no model yet: {error}") from error
        facts = _facts(name, text, contract)
        kind = "held" if facts["slot"] in HANDS else "worn"
        return Item(name, facts, self.asset(f"{path}.glb", kind))

    # clips ---------------------------------------------------------------------------------

    def _read_clip(self, name: str):
        try:
            data = self.shipped(f"animations/clips/human/{name}.glb")
        except kit.ArtError:
            return None
        return kit.read_clip(data)

    def clip(self, name: str) -> Clip:
        """Length and strike of a clip the ClipPlayer knows; also notes the files a pose may draw on."""
        names = clip_player.clip_names()
        if name not in names:
            raise unknown("clip", name, names)
        # a pose takes holds and fallbacks from other clips, so all of them are inputs
        read = {other: self._read_clip(other) for other in names}
        try:
            self.shipped("animations/actions.json")
        except kit.ArtError:
            pass  # a game without an action table
        data = read[name]
        if data is None:  # a mirrored clip has no file of its own
            data = next((c for c in read.values() if c is not None and c.meta.get("mirror") == name), None)
        if data is None:
            raise Missing(f"clip {name!r}: no file under dream/animations/clips/human")
        return Clip(float(data.times[-1]), data.meta.get("strike"))


def drop(sources: Sources, name: str) -> list[Part]:
    """The parts of the item's <id>.drop.glb, lying on the ground, for rig_height 1.2."""
    raise NotImplementedError


def _facts(name: str, text: bytes, contract: dict) -> dict:
    """The parts of a manifest that a picture uses, held to the contract."""
    fields, regions = contract["fields"], kit.load_rig().regions

    def need(ok, what: str) -> None:
        if not ok:
            raise Missing(f"{name}.json: {what}")

    try:
        facts = json.loads(text.decode("utf-8"))
        need(facts["schema"] == contract["schema"] and facts["id"] == name, "not the manifest of this item")
        need(facts["slot"] == contract["slotOfPrefix"].get(name.rsplit(".", 1)[0]), f"slot {facts['slot']!r}")
        need(facts["tier"] in fields["tier"]["values"], f"tier {facts['tier']!r}")
        need(isinstance(facts["hides"], list) and set(facts["hides"]) <= set(regions), f"hides {facts['hides']!r}")
        if facts["slot"] in HANDS:
            held = facts["held"]
            need(held["grip"] in GRIPS and isinstance(held["kind"], str), f"held {held!r}")
            second = held.get("secondHand")
            need(second is None or (len(second) == 3 and all(math.isfinite(v) for v in second)),
                 f"secondHand {second!r}")
    except (KeyError, TypeError, ValueError) as error:
        raise Missing(f"{name}.json: {type(error).__name__}: {error}") from error
    return facts


def hold_kind(item: Item) -> str:
    """The kind by which the ClipPlayer holds a held item."""
    held = item.facts["held"]
    return "lantern" if held["grip"] == "Hanging" else held["kind"]


def pose(rig, items: list[Item], clip: str | None, seconds: float) -> Pose:
    """The rest pose, or the clip's pose with what the hands hold."""
    if clip is None:
        return Pose(kit.pose(rig, {}), False)
    held = {item.facts["slot"]: item for item in items if item.facts["slot"] in HANDS}
    main, off = held.get("MainHand"), held.get("OffHand")
    second = None if main is None else main.facts["held"].get("secondHand")
    try:
        sample = clip_player.pose_at(clip, seconds, main_hand=None if main is None else hold_kind(main),
                                     off_hand=None if off is None else hold_kind(off),
                                     second_hand=None if second is None else tuple(second))
    except ValueError as error:  # the clip is known by now, so it is a kind that a manifest names
        raise Missing(f"{', '.join(item.name for item in held.values())}: {error}") from error
    return Pose(sample.joints, sample.main_hand_left)


def _rigid(mesh, matrix: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    return mesh.positions @ matrix[:3, :3].T + matrix[:3, 3], mesh.normals @ matrix[:3, :3].T


def _item_parts(rig, item: Item, posed: Pose) -> list[Part]:
    asset, slot = item.asset, item.facts["slot"]
    meshes = [asset.mesh] + ([] if asset.second is None else [asset.second])
    if slot in HANDS:
        side = "l" if slot == "OffHand" or posed.main_hand_left else "r"
        socket = "shield" if item.facts["held"]["grip"] == "Shield" else "grip"
        joint, local = rig.sockets[f"{socket}-{side}"]
        matrix = posed.joints[rig.joints.index(joint)] @ local
        placed = [_rigid(mesh, matrix) for mesh in meshes]
    else:
        placed = [kit.skin(rig, mesh, posed.joints) for mesh in meshes]
    return [Part(positions, normals, mesh.uvs, mesh.faces, asset.textures, item.facts["tier"])
            for mesh, (positions, normals) in zip(meshes, placed)]


def figure(sources: Sources, rig, items: list[Item], posed: Pose, *, body: bool) -> list[Part]:
    """The meshes of the body, without what the items hide, and of the items."""
    parts = []
    if body:
        asset = sources.asset(BODY, "body")
        hidden = {region for item in items for region in item.facts["hides"]}
        faces = [asset.mesh.faces[first:end] for region, first, end in asset.mesh.parts if region not in hidden]
        positions, normals = kit.skin(rig, asset.mesh, posed.joints)
        if faces:
            parts.append(Part(positions, normals, asset.mesh.uvs, np.concatenate(faces), asset.textures, None))
    for item in items:
        parts += _item_parts(rig, item, posed)
    return parts
