"""The order of work and the cut into files, read from the history and the files of the repository (spec 9.3 and 12,
D-28, D-33). History shows only the order in which art arrived, never that anyone has judged it."""
import ast
import json
import re
import sys
from collections.abc import Callable
from pathlib import Path

from _accept import run
from _history_git import ROOT, History, made_up

REQUIREMENTS = ("R000", "R025", "R030", "R031", "R032", "R033", "R256", "R272")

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
# The families in which each asset is a piece of work with a module of its own.
MODULE_PER_ASSET = ("equipment", "clips")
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


def shared_files(built: dict[str, list[str]], uses: dict[str, set[str]]) -> list[str]:
    """`built`: asset -> the paths it writes. `uses`: asset -> the names its module imports from its family."""
    problems, writer = [], {}
    names = {asset.split("/")[1] for asset in built}
    for asset, paths in sorted(built.items()):
        family, name = asset.split("/")
        if not paths:
            problems.append(f"{asset} writes no file")
        for path in paths:
            if path in writer:
                problems.append(f"{path} is written by {writer[path]} and by {asset}")
            writer[path] = asset
        for other in sorted(uses.get(asset, set()) & names - {name}):
            if f"{family}/{other}" in built:
                problems.append(f"{asset} imports the module of {family}/{other}")
    return problems


def imported(source: str, family: str) -> set[str]:
    """The modules of its own family that a source imports; shared ones start with "_"."""
    found = set()
    for node in ast.walk(ast.parse(source)):
        if isinstance(node, ast.Import):
            dotted = [alias.name for alias in node.names]
        elif isinstance(node, ast.ImportFrom):
            head = node.module or ""
            dotted = [f"{head}.{alias.name}".lstrip(".") for alias in node.names]
        else:
            continue
        for name in dotted:
            parts = name.split(".")
            if parts[0] == family:
                parts = parts[1:]
            if parts and parts[0] == "human":
                parts = parts[1:]
            if parts and not parts[0].startswith("_"):
                found.add(parts[0])
    return found


def cut_problems(jobs: dict[str, list[str]], sources_of: Callable[[str, str], list[str]],
                 outputs_of: Callable[[str, str], list[str]]) -> list[str]:
    """`jobs`: family -> its assets. `sources_of`: the text of every module named like an asset. `outputs_of`: the
    paths an asset writes. Equipment and clips have a module for each asset; other families, the figures among them,
    may build several assets in one. In no family do two assets write one path."""
    built, uses, problems = {}, {}, []
    for family, names in jobs.items():
        if len(names) < 2:
            continue
        for name in names:
            asset = f"{family}/{name}"
            built[asset] = outputs_of(family, name)
            if family not in MODULE_PER_ASSET:
                continue
            sources = sources_of(family, name)
            if len(sources) != 1:
                problems.append(f"{asset}: {len(sources)} modules of that name, not one")
                continue
            uses[asset] = imported(sources[0], family)
    return problems + shared_files(built, uses)


def files_per_item(paths: list[str], manifests: dict[str, dict], id_pattern: str) -> list[str]:
    """`paths`: everything in the folder of the items. `manifests`: item -> what its own <item>.json holds."""
    problems = [] if paths else ["no item is shipped"]
    for path in paths:
        item = item_of(path)
        if not re.fullmatch(id_pattern, item) or not path.endswith(SUFFIXES):
            problems.append(f"{path} is the file of no single item")
        elif ITEMS + item + ".json" not in paths:
            problems.append(f"{path} has no manifest of its own")
    for item, content in sorted(manifests.items()):
        if content.get("id") != item:
            problems.append(f"{item}.json describes {content.get('id')!r}, not its own item alone")
        if ITEMS + item + ".glb" not in paths:
            problems.append(f"{item} has no model file of its own")
        if content.get("drop", {}).get("bytes", 0) > 0 and ITEMS + item + ".drop.glb" not in paths:
            problems.append(f"{item} has no drop file of its own")
    return problems


# The requirements -----------------------------------------------------------------------------

def r025_the_contracts_that_the_work_is_cut_along_are_in_the_history():
    history = History(ROOT)
    absent = [path for path in CONTRACTS if path not in history.files or not (ROOT / path).is_file()
              or not (ROOT / path).stat().st_size]
    none_of(absent, f"R025: of the {len(CONTRACTS)} contract files these are missing or empty")


def r030_the_seams_of_motion_were_settled_before_any_art():
    """Holds as long as no clip, item or villager came first. Before there is art, only the seams are judged."""
    history = History(ROOT)
    absent = [path for path in SEAMS if path not in history.files or not (ROOT / path).is_file()]
    none_of(absent, "R030: a seam of the animation system is missing")
    none_of(too_early(history, SEAMS, art(history)), "R030: art that was made before the seams of motion")


def r032_assets_are_built_by_files_that_no_two_share():
    if str(TOOLS) not in sys.path:
        sys.path.insert(0, str(TOOLS))
    from contracts import artkit

    families: dict[str, list[str]] = {}
    for job in artkit.discover(TOOLS):
        families.setdefault(job.family, []).append(job.name)
    assert any(len(families.get(family, [])) > 1 for family in MODULE_PER_ASSET), (
        f"R032: discover({TOOLS.name}) gives no two assets of {' or '.join(MODULE_PER_ASSET)}: {families}")

    def sources_of(family: str, name: str) -> list[str]:
        return [path.read_text(encoding="utf-8") for path in (TOOLS / family).rglob(f"{name}.py")]

    def outputs_of(family: str, name: str) -> list[str]:
        return [output.path for output in artkit.fresh(family, name)]

    none_of(cut_problems(families, sources_of, outputs_of), "R032: pieces of work that share files")


def r033_every_item_has_generated_files_of_its_own():
    history = History(ROOT)
    paths = items(history)
    assert paths, f"R033: no item is shipped: the history holds no file in {ITEMS}"
    contract = json.loads((TOOLS / "contracts" / "item_manifest.json").read_text(encoding="utf-8"))
    manifests = {item_of(p): manifest(ROOT, item_of(p)) for p in paths
                 if p.endswith(".json") and re.fullmatch(contract["fields"]["id"]["pattern"], item_of(p))}
    none_of(files_per_item(paths, manifests, contract["fields"]["id"]["pattern"]), "R033: not one file per item")


def plate_set_history() -> History:
    """The history, once the plate set with sword and shield is complete in it; red until then."""
    history = History(ROOT)
    none_of(first_set_missing(history), "the first set (plate, long sword, kite shield) is not complete")
    return history


def r031_contracts_then_the_plate_set_then_other_art():
    history = plate_set_history()
    none_of(missing(history, CONTRACTS), "R031: contracts are missing")
    none_of(too_early(history, CONTRACTS, art(history)), "R031: art made before the contracts")
    none_of(too_early(history, FIRST_FILES, must_wait(history)), "R031: art that did not wait for the early proof")


def r256_the_other_sets_came_after_the_first_set():
    """Green shows the order in history only, not that the user has judged. The user has to look at the plate set in the
    game (DREAM_NEW_FIGURE=1; the report of the slice that makes the set says what to run) and say what they think of
    it before the leather, iron and sorcerer sets are made."""
    history = plate_set_history()
    others = of_other_sets(history)
    assert others, "R256: the history holds no item of the leather, iron or sorcerer set yet"
    none_of(too_early(history, FIRST_FILES, others + villagers(history)), "R256: made before the first set was done")


def r272_weapons_and_villagers_waited_but_clips_need_not():
    """D-33: other weapons and shields, their drops and the villagers wait for the judgement of the first set, as the
    other sets do. Clips do not, so no clip is judged here. Green shows the order only, not that the user has judged."""
    history = plate_set_history()
    waited = [p for p in must_wait(history) if item_of(p).startswith("held.") or p.startswith(VILLAGERS)]
    none_of(too_early(history, FIRST_FILES, waited), "R272: weapons or villagers made before the first set was done")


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


def r000_assets_with_files_of_their_own_pass():
    built = {"equipment/cap": ["a/cap.glb"], "equipment/vest": ["a/vest.glb"], "clips/walk": ["c/walk.glb"]}
    uses = {"equipment/cap": imported("from equipment import _leather\nimport equipment._bands", "equipment")}
    assert shared_files(built, uses) == []


def r000_a_shared_file_an_empty_build_and_a_borrowed_module_are_found():
    built = {"equipment/cap": ["a/all.json"], "equipment/vest": ["a/all.json"], "equipment/axe": []}
    for source in ("from equipment import cap", "import equipment.cap", "from equipment.cap import ROWS",
                   "from . import cap", "import cap"):
        assert len(shared_files(built, {"equipment/vest": imported(source, "equipment")})) == 3, source


def _cut(jobs: dict[str, list[str]], modules: tuple[str, ...], outputs: dict[str, str] | None = None) -> list[str]:
    """The judgement on made-up assets: `modules` have one of their name, each writes its own file unless told."""
    return cut_problems(jobs, lambda family, name: ["import math"] if f"{family}/{name}" in modules else [],
                        lambda family, name: [(outputs or {}).get(name, f"{family}/{name}.glb")])


FIGURES = {"figure": ["human", "human-vendor", "human-smith", "human-warden"]}


def r000_figures_of_one_module_pass_with_a_file_each():
    assert _cut(FIGURES, ()) == []


def r000_figures_that_write_one_path_are_refused():
    found = _cut(FIGURES, (), {"human-smith": "figure/human.glb"})
    assert len(found) == 1 and "figure/human.glb" in found[0], found


def r000_an_equipment_asset_without_its_module_is_refused():
    found = _cut({"equipment": ["cap", "vest"]}, ("equipment/cap",))
    assert len(found) == 1 and "equipment/vest" in found[0], found


def r000_one_file_per_item_passes():
    files = made_up_item("worn.head.cap", None)
    manifests = {"worn.head.cap": json.loads(files[ITEMS + "worn.head.cap.json"])}
    assert files_per_item(sorted(files), manifests, r"worn\.head\.[a-z]+") == []


def r000_a_shared_and_a_missing_item_file_are_found():
    pattern = r"worn\.head\.[a-z]+"
    cap = {"worn.head.cap": {"id": "worn.head.cap", "drop": {"bytes": 4}}}
    whole = [ITEMS + "worn.head.cap" + suffix for suffix in SUFFIXES]
    assert files_per_item([], {}, pattern)
    assert len(files_per_item(whole + [ITEMS + "catalogue.json"], cap, pattern)) == 1
    assert len(files_per_item(whole + [ITEMS + "worn.head.helm.glb"], cap, pattern)) == 1
    assert len(files_per_item(whole[:1], cap, pattern)) == 2
    assert len(files_per_item(whole, {"worn.head.cap": {"id": "worn.head.helm"}}, pattern)) == 1


run(r025_the_contracts_that_the_work_is_cut_along_are_in_the_history,
    r030_the_seams_of_motion_were_settled_before_any_art, r032_assets_are_built_by_files_that_no_two_share,
    r033_every_item_has_generated_files_of_its_own, r000_assets_with_files_of_their_own_pass,
    r000_a_shared_file_an_empty_build_and_a_borrowed_module_are_found, r000_figures_of_one_module_pass_with_a_file_each,
    r000_figures_that_write_one_path_are_refused, r000_an_equipment_asset_without_its_module_is_refused,
    r000_one_file_per_item_passes,
    r000_a_shared_and_a_missing_item_file_are_found, r031_contracts_then_the_plate_set_then_other_art,
    r256_the_other_sets_came_after_the_first_set, r272_weapons_and_villagers_waited_but_clips_need_not,
    r000_the_right_order_passes, r000_art_before_the_contracts_is_found,
    r000_another_set_before_the_plate_set_is_found, r000_a_weapon_in_the_commit_of_the_plate_set_is_found,
    r000_a_branch_merged_beside_the_plate_set_is_not_after_it,
    r000_a_plate_set_without_a_drop_or_its_set_is_not_complete)
