"""The skills, the documents and the ledger describe what the repository is now.

Each test holds the stale statement as a pattern and the true one with its fact read from the code, so that a document
which only drops the subject stays red, and so does one that keeps the old sentence beside the new. The r000_ tests
show the measures on made-up text.
"""
import tempfile
from pathlib import Path

from _accept import run
from _documents_text import adding, how_to, judge, missing_paths, named_paths, plain, sections

REQUIREMENTS = ("R000",)

ROOT = Path(__file__).resolve().parents[5]


def check(problems: list[str]) -> None:
    assert not problems, "\n  " + "\n  ".join(problems)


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


run(r000_marks_and_line_breaks_do_not_hide_a_statement,
    r000_a_true_document_passes_and_each_fault_fails,
    r000_a_denied_statement_is_not_the_statement,
    r000_a_section_holds_its_subsections,
    r000_a_how_to_is_found_by_what_it_adds_and_where,
    r000_named_paths_must_exist)
