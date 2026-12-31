"""The order of work and the cut into files, read from the history and the files of the repository (spec 9.3 and 12,
D-28, D-33). History shows only the order in which art arrived, never that anyone has judged it."""
import ast
import json
import re
import sys
from pathlib import Path

from _accept import run
from _history_git import ROOT, History, made_up

REQUIREMENTS = ("R000",)

TOOLS = ROOT / "tools" / "ui-assets"
ITEMS = "dream/animations/equipment/"
CLIPS = "dream/animations/clips/"
VILLAGERS = "dream/animations/npcs/human-"

# The locked files of the shared branch; the seams of the animation system are among them.
SEAMS = (
    "dream/Rendering/Contracts/ActorMotionInputs.cs",
    "dream/Rendering/Contracts/ActorPose.cs",
    "dream/Rendering/Contracts/HumanJoints.cs",
    "dream/Rendering/Contracts/IActorDrawFacts.cs",
    "dream/Rendering/Contracts/IEnemyPoseSource.cs",
    "dream/animations/actions.json",
    "tools/ui-assets/contracts/clip_format.json",
    "tools/ui-assets/contracts/clip_player.py",
    "tools/ui-assets/contracts/human_rig.json",
)
CONTRACTS = SEAMS + (
    "dream/Rendering/Contracts/GearPreview.cs",
    "dream/Rendering/Contracts/IEquipmentCatalog.cs",
    "tools/ui-assets/contracts/actor_asset.json",
    "tools/ui-assets/contracts/actor_look.py",
    "tools/ui-assets/contracts/artkit.py",
    "tools/ui-assets/contracts/body_form.json",
    "tools/ui-assets/contracts/item_manifest.json",
    "tools/ui-assets/contracts/picture_tool.md",
)

# D-28: the plate set, shown with long sword and kite shield. The user judges it first (D-33).
PLATE = ("worn.head.greathelm", "worn.body.plate-cuirass", "worn.hands.plate-gauntlets", "worn.legs.plate-greaves",
         "worn.feet.plate-sabatons", "worn.back.grave-mantle")
FIRST = PLATE + ("held.weapon.sword", "held.shield.kite")
OTHER_SETS = ("leather", "iron", "sorcerer")
SUFFIXES = (".json", ".glb", ".drop.glb")
FIRST_FILES = tuple(ITEMS + item + suffix for item in FIRST for suffix in SUFFIXES)


def item_of(path: str) -> str:
    name = path[len(ITEMS):]
    for suffix in (".drop.glb", ".glb", ".json"):
        if name.endswith(suffix):
            return name.removesuffix(suffix)
    return name


def manifest(repo: Path, item: str) -> dict:
    path = repo / f"{ITEMS}{item}.json"
    return json.loads(path.read_text(encoding="utf-8")) if path.is_file() else {}


def items(history: History) -> list[str]:
    return sorted(path for path in history.files if path.startswith(ITEMS))


def villagers(history: History) -> list[str]:
    return sorted(path for path in history.files if path.startswith(VILLAGERS))


def art(history: History) -> list[str]:
    """Every file of a set, a weapon, a villager or a clip."""
    return items(history) + villagers(history) + sorted(p for p in history.files if p.startswith(CLIPS))


def too_early(history: History, earlier: tuple[str, ...], later: list[str]) -> list[str]:
    """One line for each file of `later` that was not built on top of all of `earlier`."""
    problems = []
    for path in later:
        missed = [first for first in earlier if not history.before(first, path)]
        if missed:
            problems.append(f"{path} (commit {history.added[path][:8]}) was not built after {missed[0]} "
                            f"(commit {history.added[missed[0]][:8]}), one of {len(missed)} it had to follow")
    return problems


def missing(history: History, wanted: tuple[str, ...]) -> list[str]:
    return [f"{path} is not in the history" for path in wanted if path not in history.files]


def first_set_missing(history: History) -> list[str]:
    """What stops the plate set, with sword and shield, from being complete: model, manifest and drop of each."""
    problems = missing(history, FIRST_FILES)
    problems += [f"{item}: its manifest does not say set plate" for item in PLATE
                 if ITEMS + item + ".json" in history.files and manifest(history.repo, item).get("set") != "plate"]
    return problems


def must_wait(history: History) -> list[str]:
    """What waits for the judgement of the first set (D-33): all other art in its style. Clips do not wait."""
    return [p for p in items(history) if item_of(p) not in FIRST] + villagers(history)


def of_other_sets(history: History) -> list[str]:
    return [p for p in items(history) if item_of(p) not in FIRST
            and manifest(history.repo, item_of(p)).get("set") in OTHER_SETS]


def none_of(problems: list[str], what: str) -> None:
    shown = "\n  ".join(problems[:8])
    assert not problems, f"{what}: {len(problems)} problems\n  {shown}"


# The measures, shown on made-up repositories -----------------------------------------------

def made_up_item(item: str, kind_of_set: str | None) -> dict[str, object]:
    return {f"{ITEMS}{item}.json": json.dumps({"id": item, "set": kind_of_set, "drop": {"bytes": 4}}),
            f"{ITEMS}{item}.glb": f"model of {item}", f"{ITEMS}{item}.drop.glb": f"drop of {item}"}


def made_up_first_set() -> dict[str, object]:
    files = {}
    for item in FIRST:
        files |= made_up_item(item, "plate" if item in PLATE else None)
    return files


def r000_the_right_order_passes():
    with made_up() as repo:
        repo.commit({path: "contract" for path in CONTRACTS})
        repo.commit({CLIPS + "walk.glb": "clip"})  # a clip does not wait
        repo.commit(made_up_first_set())
        repo.commit(made_up_item("worn.body.leather-vest", "leather") | made_up_item("held.weapon.axe", None))
        repo.commit({VILLAGERS + "smith.glb": "villager"})
        history = History(repo.root)
        assert first_set_missing(history) == [] == too_early(history, CONTRACTS, art(history))
        assert too_early(history, FIRST_FILES, must_wait(history)) == []
        assert len(of_other_sets(history)) == 3, of_other_sets(history)


def r000_art_before_the_contracts_is_found():
    with made_up() as repo:
        repo.commit({CLIPS + "walk.glb": "clip"})
        repo.commit({path: "contract" for path in CONTRACTS})
        history = History(repo.root)
        assert len(too_early(history, SEAMS, art(history))) == 1


def r000_another_set_before_the_plate_set_is_found():
    with made_up() as repo:
        repo.commit(made_up_item("worn.body.leather-vest", "leather"))
        repo.commit(made_up_first_set())
        history = History(repo.root)
        assert len(too_early(history, FIRST_FILES, must_wait(history))) == 3


def r000_a_weapon_in_the_commit_of_the_plate_set_is_found():
    with made_up() as repo:
        repo.commit(made_up_first_set() | made_up_item("held.weapon.axe", None))
        history = History(repo.root)
        assert len(too_early(history, FIRST_FILES, must_wait(history))) == 3
        assert of_other_sets(history) == []


def r000_a_branch_merged_beside_the_plate_set_is_not_after_it():
    with made_up() as repo:
        repo.branch("side")
        repo.commit({VILLAGERS + "smith.glb": "villager"})
        repo.switch("main")
        repo.commit(made_up_first_set())
        repo.merge("side")
        history = History(repo.root)
        assert len(too_early(history, FIRST_FILES, must_wait(history))) == 1


def r000_a_plate_set_without_a_drop_or_its_set_is_not_complete():
    with made_up() as repo:
        files = made_up_first_set()
        del files[f"{ITEMS}held.shield.kite.drop.glb"]
        files |= made_up_item("worn.head.greathelm", None)
        repo.commit(files)
        assert len(first_set_missing(History(repo.root))) == 2


run(r000_the_right_order_passes, r000_art_before_the_contracts_is_found,
    r000_another_set_before_the_plate_set_is_found, r000_a_weapon_in_the_commit_of_the_plate_set_is_found,
    r000_a_branch_merged_beside_the_plate_set_is_not_after_it,
    r000_a_plate_set_without_a_drop_or_its_set_is_not_complete)
