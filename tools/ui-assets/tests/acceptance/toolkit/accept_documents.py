"""The skills, the documents and the ledger describe what the repository is now.

Each test holds the stale statement as a pattern and the true one with its fact read from the code, so that a document
which only drops the subject stays red, and so does one that keeps the old sentence beside the new. The r000_ tests
show the measures on made-up text.
"""
import re
import tempfile
from pathlib import Path

from _accept import run
from _documents_text import adding, how_to, judge, missing_paths, named_paths, plain, sections

REQUIREMENTS = ("R000", "R201", "R226", "R227", "R228",
                "R229", "R235")

ROOT = Path(__file__).resolve().parents[5]
SKILL = "skills/generating-dream-assets"
RENDERING = "docs/rendering-and-assets.md"
BRIEF = "docs/handoff/graphics-stack-brief.md"
NO_TONEMAP = r"\b(?:no|without(?: a| any)?) (?:(?:hdr(?: target)?|bloom|gamma encode),? (?:or )?)*tone[- ]?map"
TONE_PASS = (r"tone[- ]?(?:map|shoulder|curve)|shoulder[^.]{0,80}(?:knee|roll|compress|clip)"
             r"|(?:knee|roll|compress)[^.]{0,80}shoulder|postTone")


def read(path: str) -> str:
    return (ROOT / path).read_text(encoding="utf-8")


def read_all(pattern: str) -> list[str]:
    files = sorted(ROOT.glob(pattern))
    assert files, f"no file matches {pattern}"
    return [path.read_text(encoding="utf-8") for path in files]


def check(problems: list[str]) -> None:
    assert not problems, "\n  " + "\n  ".join(problems)


def fact(path: str, pattern: str) -> str:
    """What the code says, as the first group of `pattern`; a pattern that finds nothing is red, never a pass."""
    found = re.search(pattern, read(path))
    assert found, f"{path} no longer holds {pattern!r}: the fact this document test reads has moved"
    return found[1]


# self-tests of the measures -----------------------------------------------------------------------

def r000_marks_and_line_breaks_do_not_hide_a_statement():
    assert plain("## Head\n- There is **no**\n  `tonemap`, see a_b.") == "Head There is no tonemap, see a_b."


def r000_a_true_document_passes_and_each_fault_fails():
    stale, true = {"the size of 144": r"\b144 bytes"}, {"the size of 272": r"\b272 bytes"}
    check(judge("The block is **272 bytes**.", stale, true))
    assert judge("The block is 144 bytes.", stale, true), "a stale statement passed"
    assert judge("The block is a block.", stale, true), "a document that drops the subject passed"
    assert judge("It is 144\nbytes. It is 272 bytes.", stale, true), "the old sentence beside the new passed"


def r000_a_denied_statement_is_not_the_statement():
    stale = {"a fixed rig": r"fixed rig"}
    check(judge("The camera is no longer a fixed rig.", stale, {}))
    assert judge("The camera is a fixed rig.", stale, {})


def r000_a_section_holds_its_subsections():
    text = "# Title\nintro\n## A\none\n### B\ntwo\n```\n# not a heading\n```\n## C\nthree"
    assert [s.splitlines()[0] for s in sections(text)] == ["## A", "### B", "## C"]
    assert "two" in sections(text)[0] and "three" not in sections(text)[0]


def r000_a_how_to_is_found_by_what_it_adds_and_where():
    folder = "tools/ui-assets/equipment/"
    for kind, heading in (("item", "Adding an item"), ("set", "Add a new armour set"),
                          ("set", "To add an item, a set or a clip"), ("clip", "Adding a gait clip")):
        assert adding(f"## {heading}\nWrite tools\\ui-assets\\equipment\\x.py", kind, folder), (kind, heading)
    assert not adding("## Adding an item\nAdd a model to WeaponMeshCatalog.", "item", folder), "no new folder"
    assert not adding("## Equipment\nThe modules lie in tools/ui-assets/equipment/.", "item", folder), "no how-to"
    assert not adding(f"## Gates\nAdd it to the expected set of {folder}.", "set", folder), "a gate's set is not one"
    assert not adding(f"## Adding an item\nSee {folder}.", "clip", folder), "an item how-to is none for clips"


def r000_named_paths_must_exist():
    text = "Run `python tools\\a\\gen.py`, write tools/a/<visual id>.py and dream/x/*.glb, see docs/gone.md."
    assert named_paths(text) == ["docs/gone.md", "dream/x", "tools/a", "tools/a/gen.py"]
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        (root / "tools" / "a").mkdir(parents=True)
        (root / "tools" / "a" / "gen.py").touch()
        (root / "dream" / "x").mkdir(parents=True)
        assert missing_paths(text, root) == ["names docs/gone.md, which does not exist"]
        good = ["## Adding a clip\nWrite tools/a/<clip>.py."]
        check(how_to("the skills", good, "clip", "tools/a", root))
        assert how_to("the skills", [good[0] + " Then tools/gone.py."], "clip", "tools/a", root)
        assert how_to("the skills", [], "clip", "tools/a", root), "no document at all passed"


# the requirements -------------------------------------------------------------------------------

def r201_the_asset_skill_has_no_rule_against_an_equipment_generator():
    documents = [read(f"{SKILL}/SKILL.md"), *read_all(f"{SKILL}/references/*.md")]
    text = "\n\n".join(documents)
    check(judge(text, {
        "that equipment has no generator": r"(have|has|with) no generator|no equipment generator",
        "that nobody adds one": r"do not add one|do not look for a `?gen_equipment",
        "that a new item costs no asset": r"costs? no (asset|GLB)",
    }, {"where the design module of an item goes (tools/ui-assets/equipment/)": r"tools[/\\]ui-assets[/\\]equipment\b"}))


def says_how_to_add(kind: str, folder: str) -> None:
    """The skills, the rendering document and the ledger each say it."""
    problems = []
    for source, pattern in (("the skills", "skills/**/*.md"), (RENDERING, RENDERING), ("the ledger", "docs/ledger/**/*.md")):
        problems += how_to(source, read_all(pattern), kind, folder, ROOT)
    check(problems)


def r226_the_new_way_to_add_an_item_is_written_down():
    says_how_to_add("item", "tools/ui-assets/equipment")


def r227_the_new_way_to_add_a_set_is_written_down():
    says_how_to_add("set", "tools/ui-assets/equipment")


def r228_the_new_way_to_add_a_clip_is_written_down():
    says_how_to_add("clip", "tools/ui-assets/clips")


def r229_the_graphics_brief_no_longer_denies_the_target_the_tone_pass_specular_and_zoom():
    fact("dream/Rendering/Post/SceneTarget.cs", r"(Rgba16f)")
    fact("dream/shaders/surface.glsl", r"(Blinn-Phong)")
    fact("dream/Client/CameraControl/TacticalCameraLimits.cs", r"(MaxDistanceCap)")
    check(judge(read(BRIEF), {
        "that the only FBO is the shadow map": r"only (?:fbo|framebuffer)[^.]{0,60}shadow map",
        "that there is no HDR target": r"\bno (?:hdr target|post[- ](?:processing )?chain)",
        "that there is no tonemap": NO_TONEMAP,
        "that there is no specular": r"\bno specular",
        "that the zoom is fixed": r"\bfixed (?:rig|zoom|distance)\b|zoom (?:is )?fixed",
    }, {
        "that the world is drawn into an HDR target": r"\bHDR\b|RGBA16F",
        "what rolls off the bright end": TONE_PASS,
        "that there is specular light": r"specular",
        "that the camera zooms": r"zoom[^.]{0,100}(?:range|between|from \d|to \d|wheel|adjust|in and out)"
                                 r"|(?:range|variable|adjustable|wheel)[^.]{0,60}zoom",
    }))


def r235_the_agent_guide_no_longer_says_the_world_pass_has_no_tonemap():
    fact("dream/shaders/postTone.glsl", r"(dreamTone\w+)")
    check(judge(read("AGENTS.md"), {"that the world pass has no tonemap": NO_TONEMAP},
                {"what rolls off the bright end": TONE_PASS, "that render colours are albedo": r"albedo"}))


run(r000_marks_and_line_breaks_do_not_hide_a_statement,
    r000_a_true_document_passes_and_each_fault_fails,
    r000_a_denied_statement_is_not_the_statement,
    r000_a_section_holds_its_subsections,
    r000_a_how_to_is_found_by_what_it_adds_and_where,
    r000_named_paths_must_exist,
    r201_the_asset_skill_has_no_rule_against_an_equipment_generator,
    r226_the_new_way_to_add_an_item_is_written_down,
    r227_the_new_way_to_add_a_set_is_written_down,
    r228_the_new_way_to_add_a_clip_is_written_down,
    r229_the_graphics_brief_no_longer_denies_the_target_the_tone_pass_specular_and_zoom,
    r235_the_agent_guide_no_longer_says_the_world_pass_has_no_tonemap)
