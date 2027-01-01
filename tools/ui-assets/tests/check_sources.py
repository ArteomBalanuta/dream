"""Generator hygiene: no reads of reference images, fonts or network; no source-game names.

Two import rules. Our own modules are allowed by place: the modules of tools/ui-assets/, artkit/, contracts/ and
pictures/ for every file, a family folder for its own files and for contracts/, and a folder below tests/ for itself and
the family of its name. Everything from outside is a closed list with a stated count.
"""
import ast
import io
import json
import re
import sys
import tempfile
import tokenize
from pathlib import Path

GATE = "quick"

ROOT = Path(__file__).resolve().parents[3]
TOOLS = ROOT / "tools" / "ui-assets"
UI = ROOT / "dream" / "ui"
SHARED = ("artkit", "contracts", "pictures")
FAMILIES = ("equipment", "clips", "figure")
# Adding a name here means changing the count below too, so a wider list cannot slip in unnoticed.
OUTSIDE = frozenset({"__future__", "argparse", "concurrent", "dataclasses", "hashlib", "importlib", "io", "json", "math",
                     "numpy", "os", "pathlib", "PIL", "re", "struct", "sys", "tempfile", "time", "typing", "zlib"})
OUTSIDE_COUNT = 20
# importlib.import_module with a name that is not a constant hides what is imported. These files may do it anywhere.
ANY_NAME_FILES = {"build_all.py", "contracts/_forward.py"}
# (file, the exact source of the call) -> why this one call may. Each entry covers one call, and a stale one fails.
NAME_ALLOW = {
    ("gen_iso.py", "importlib.import_module(m)"): "loads the sibling gen_iso_* modules listed in its MODULES",
    ("gen_props.py", "importlib.import_module(module)"): "loads the sibling gen_iso_* scene its caller names",
}
BAD_STR = re.compile(r"reference|\.webp|fonts|\.ttf|\.otf|https?:|screenshot", re.I)
# Every file read in a generator must be of generated output or of a sibling tool file. This is THE place a read
# of art the project did not generate would have to be caught, so it is an ERROR with a named allow-list. It used
# to `print` a note and append nothing to errs, which meant no read in any generator could fail the gate while the
# comment above it said "must": a comment that overstates a gate is how the next reader trusts something that is
# not there.
#
# uiart.py is exempt, deliberately and narrowly: it is the shared toolkit, and this chain's file I/O lives there on
# purpose (save_png, the atlas validators, sprite_pixels, the shipped-bytes gates, tokens.json). All twelve of its
# reads are of a generated atlas, a temp render or its own tokens.json. Keeping the rule on the generators is
# keeping it where a reference image would actually be reached for.
READ_EXEMPT_FILES = {"uiart.py"}
# (file, the exact source of the call) -> why this read is legitimate. Anything else is a failure. Keyed on the
# source text and not the line number, so inserting a line above a read cannot silently re-classify it.
READ_ALLOW = {
    ("gen_char_player.py", "path.read_bytes()"):
        "re-reads the GLB it has just written, to print its size and sha1",
    ("gen_items.py", '(items / "items.json").read_text(encoding="utf-8")'):
        "preview(): reads back the atlas json it has just written",
    ("gen_items.py", "Image.open(items / image)"):
        "preview(): reads back the variant sheets it has just written",
    ("gen_particles.py", 'Image.open(Path(out_root) / "particles" / "particles.png")'):
        "preview(): reads back the sheet it has just written",
    ("enginelook.py", '(root / name).read_text(encoding="utf-8")'):
        "reads the engine's shader sources, to hold its own copy of their constants to them",
    ("enginelook.py", '(_shader_dir() / name).read_text(encoding="utf-8")'):
        "reads the engine's shader sources, to hold its own copy of their constants to them",
    ("enginelook.py", '(_shader_dir() / "clouds.glsl").read_text(encoding="utf-8")'):
        "reads the engine's cloud shader, to hold its own copy of its constants to it",
}
# Loading a module from a path, which only a family's _family.py may do.
PATH_LOADERS = frozenset({"spec_from_file_location", "SourceFileLoader", "SourcelessFileLoader", "ExtensionFileLoader"})
# numpy's file readers. In a folder they count as reads, like open().
NUMPY_READERS = frozenset({"load", "fromfile", "loadtxt", "genfromtxt", "memmap"})


def segment(src: str, node: ast.AST) -> str:
    return " ".join((ast.get_source_segment(src, node) or "").split())


def folder_below_tests(folder: list[str]) -> str | None:
    """X for a file anywhere below tests/X/."""
    return folder[1] if len(folder) > 1 and folder[0] == "tests" else None


def is_ours(name: str, folder: list[str], files: set[str]) -> bool:
    """Whether a file in `folder` may import `name` as a module of our own. `files`: every .py below TOOLS."""
    top, _, rest = name.partition(".")
    test = folder_below_tests(folder)
    if top in SHARED:
        return True
    if top in FAMILIES:
        return folder[:1] == ["contracts"] or top == test or folder[:1] == [top]
    if top == "tests":
        return test is not None and rest.split(".")[0] == test
    if f"{top}.py" in files:
        return True
    # by its bare name: a module beside the file, or at the top of its own test or family folder
    near = ["/".join(folder), f"tests/{test}" if test else "/".join(folder[:1])]
    return any(d and (f"{d}/{top}.py" in files or any(f.startswith(f"{d}/{top}/") for f in files)) for d in near)


def scan(rel: str, src: str, files: set[str]) -> tuple[list[str], set, set]:
    """Every rule on one file, `rel` its path below TOOLS. Returns (failures, READ_ALLOW hits, NAME_ALLOW hits)."""
    errs: list[str] = []
    seen_reads: set = set()
    seen_names: set = set()
    parts = rel.split("/")
    folder = parts[:-1]
    test = folder_below_tests(folder)
    contract_check = folder == ["contracts"] and parts[-1].startswith("check_")
    # checks need subprocess and ast, and read what they judge
    any_stdlib = test is not None or contract_check
    may_read = any_stdlib or rel == "artkit/store.py" or folder[:1] == ["pictures"] or rel in READ_EXEMPT_FILES
    may_load_path = len(parts) == 2 and parts[0] in FAMILIES and parts[1] == "_family.py"
    tree = ast.parse(src)

    def fail(node: ast.AST, message: str) -> None:
        errs.append(f"{rel}:{node.lineno}: {message}")

    def allowed(name: str) -> bool:
        top = name.split(".")[0]
        return top in OUTSIDE or (any_stdlib and top in sys.stdlib_module_names) or is_ours(name, folder, files)

    def allowed_relative(level: int, name: str) -> bool:
        keep = len(folder) - (level - 1)
        return keep > 0 and is_ours(".".join(folder[:keep] + [name]), folder, files)

    importers = {"import_module"}
    for n in ast.walk(tree):
        if isinstance(n, ast.ImportFrom) and n.module == "importlib":
            importers |= {a.asname for a in n.names if a.name == "import_module" and a.asname}
    called: set[int] = set()
    numpy_names = {"np", "numpy"} | {a.asname for n in ast.walk(tree) if isinstance(n, ast.Import)
                                     for a in n.names if a.name == "numpy" and a.asname}
    # the old top-level generators keep the rule they had
    numpy_reads_refused = bool(folder) and not may_read

    for n in ast.walk(tree):
        if isinstance(n, ast.Import):
            for a in n.names:
                if not allowed(a.name) or (not any_stdlib and "ImageFont" in a.name):
                    fail(n, f"import {a.name}")
        elif isinstance(n, ast.ImportFrom):
            module = n.module or ""
            prefix = f"{module}." if module else ""
            if n.level:
                ok = all(allowed_relative(n.level, prefix + a.name) for a in n.names)
            else:
                ok = all(allowed(prefix + a.name) for a in n.names)
            if not ok or (not any_stdlib and "ImageFont" in module):
                fail(n, f"import {'.' * n.level}{module}")
            if not any_stdlib and any(a.name == "ImageFont" for a in n.names):
                fail(n, "ImageFont import")
            for a in n.names:
                if not may_load_path and a.name in PATH_LOADERS:
                    fail(n, f"{a.name}: only a family's _family.py loads a module by path")
                if numpy_reads_refused and module == "numpy" and a.name in NUMPY_READERS:
                    fail(n, f"reads files with numpy.{a.name}")

        if isinstance(n, ast.Call):
            func = n.func
            attr = func.attr if isinstance(func, ast.Attribute) else None
            plain = func.id if isinstance(func, ast.Name) else None
            if attr == "import_module" or plain in importers:
                called.add(id(func))
                target = n.args[0] if n.args else None
                if isinstance(target, ast.Constant) and isinstance(target.value, str):
                    name = target.value.lstrip(".")
                    level = len(target.value) - len(name)
                    if not (allowed_relative(level, name) if level else allowed(name)):
                        fail(n, f"import {target.value}")
                elif rel not in ANY_NAME_FILES:
                    key = (rel, segment(src, n))
                    if key in NAME_ALLOW and key not in seen_names:
                        seen_names.add(key)
                    else:
                        fail(n, f"import_module with a variable name: {key[1][:70]!r}")
            # the old generators keep the rule they had; a built-in open() is refused in the new places too
            if not may_read and (attr in ("open", "read_bytes", "read_text") or (folder and plain == "open")):
                key = (rel, segment(src, n))
                if key in READ_ALLOW:
                    seen_reads.add(key)
                else:
                    fail(n, f"reads {key[1][:70]!r} - not a classified read of generated output or a sibling tool file "
                            f"(add it to READ_ALLOW with the reason, or stop reading it)")
            if not any_stdlib and plain in ("exec", "eval", "__import__"):
                fail(n, plain)

        word = n.attr if isinstance(n, ast.Attribute) else n.id if isinstance(n, ast.Name) else None
        if word in importers and id(n) not in called and rel not in ANY_NAME_FILES:
            fail(n, "import_module handed on: its name cannot be checked")
        if word in PATH_LOADERS and not may_load_path:
            fail(n, f"{word}: only a family's _family.py loads a module by path")
        if (numpy_reads_refused and isinstance(n, ast.Attribute) and n.attr in NUMPY_READERS
                and isinstance(n.value, ast.Name) and n.value.id in numpy_names):
            fail(n, f"reads files with numpy.{n.attr}")
        if any_stdlib:
            continue
        if isinstance(n, ast.Attribute) and n.attr in ("ImageFont", "truetype", "load_default"):
            fail(n, n.attr)
        if isinstance(n, ast.Constant) and isinstance(n.value, str) and BAD_STR.search(n.value) and len(n.value) < 200:
            fail(n, f"string {n.value[:60]!r}")

    if not any_stdlib:
        for tok in tokenize.generate_tokens(io.StringIO(src).readline):
            if tok.type == tokenize.NAME and tok.string in ("ImageFont", "urllib", "requests"):
                errs.append(f"{rel}:{tok.start[0]}: token {tok.string}")
    return errs, seen_reads, seen_names


def scanned(tools: Path) -> list[Path]:
    """The top-level files, and everything below the other places. A folder that is not there yet is no error."""
    found = set(tools.glob("*.py"))
    for name in (*SHARED, *FAMILIES):
        found |= set((tools / name).rglob("*.py"))
    # files directly in tests/ stay outside
    found |= {p for p in (tools / "tests").rglob("*.py") if p.parent != tools / "tests"}
    return sorted(found)


def stale_errors(seen_reads: set, seen_names: set) -> list[str]:
    return [f"{title} entry {key} is stale: no generator makes that {what} any more - drop it, so the allow-list "
            f"cannot grow into a blanket exemption"
            for title, allow, seen, what in (("READ_ALLOW", READ_ALLOW, seen_reads, "read"),
                                             ("NAME_ALLOW", NAME_ALLOW, seen_names, "import"))
            for key in sorted(allow) if key not in seen]


def count_errors(names: frozenset[str]) -> list[str]:
    if len(names) == OUTSIDE_COUNT:
        return []
    return [f"{len(names)} modules from outside are allowed, the stated count is {OUTSIDE_COUNT}"]


# Probes: made-up files that show each rule is live. (path, source, part of the expected failure)
PROBE_FILES = {"uiart.py", "forge.py", "tests/check_art.py", "equipment/_family.py", "equipment/plate.py",
               "clips/_family.py", "clips/play.py", "clips/human/walk.py", "figure/form.py", "contracts/_forward.py",
               "tests/acceptance/_accept.py", "tests/equipment/helper.py"}
_PLATE = 'Path("ref" + "erence/plates/hud.png")'
REFUSED = [
    ("gen_probe.py", f"from pathlib import Path\nImage.open({_PLATE})\n", "reads "),
    ("equipment/plate.py", "import scipy\n", "import scipy"),
    ("tests/equipment/check_x.py", "import scipy\n", "import scipy"),
    ("equipment/plate.py", "import requests\n", "import requests"),
    ("tests/equipment/check_x.py", "import requests\n", "import requests"),
    ("gen_probe.py", "import csv\n", "import csv"),
    ("figure/form.py", "import subprocess\n", "import subprocess"),
    ("contracts/artkit.py", "import ast\n", "import ast"),
    ("gen_probe.py", "from tests import check_art\n", "import tests"),
    ("equipment/plate.py", "import tests.equipment.helper\n", "import tests.equipment.helper"),
    ("contracts/artkit.py", "from tests.equipment import helper\n", "import tests.equipment"),
    ("tests/toolkit/check_x.py", "from tests.equipment import helper\n", "import tests.equipment"),
    ("tests/toolkit/check_x.py", "import helper\n", "import helper"),
    ("tests/acceptance/accept_x.py", "from .. import check_art\n", "import .."),
    ("clips/play.py", "from figure import form\n", "import figure"),
    ("equipment/plate.py", "import clips.play\n", "import clips.play"),
    ("tests/equipment/check_x.py", "from clips import play\n", "import clips"),
    ("artkit/mesh.py", "from equipment import plate\n", "import equipment"),
    ("gen_probe.py", "import figure.form\n", "import figure.form"),
    ("figure/form.py", "import plate\n", "import plate"),
    ("gen_probe.py", "from . import forge\n", "import ."),
    ("figure/form.py", "from ..clips import play\n", "import ..clips"),
    ("figure/form.py", 'import importlib\nimportlib.import_module("clips.play")\n', "import clips.play"),
    ("equipment/plate.py", 'from importlib import import_module as load\nload("scipy")\n', "import scipy"),
    ("equipment/plate.py", "import importlib\nimportlib.import_module(name)\n", "variable name"),
    ("gen_probe.py", "import importlib\nimportlib.import_module(m)\n", "variable name"),
    ("gen_iso.py", "import importlib\nimportlib.import_module(m)\nimportlib.import_module(m)\n", "variable name"),
    ("gen_iso.py", "import importlib\nimportlib.import_module(other)\n", "variable name"),
    ("figure/_family.py", "import importlib\nload = importlib.import_module\n", "handed on"),
    ("equipment/plate.py", 'import importlib.util\nimportlib.util.spec_from_file_location("a", p)\n', "by path"),
    ("contracts/_forward.py", "from importlib.util import spec_from_file_location\n", "by path"),
    ("equipment/plate.py", "from importlib.machinery import SourceFileLoader\n", "by path"),
    ("figure/form.py", "from importlib.machinery import SourcelessFileLoader as Loader\n", "by path"),
    ("contracts/_forward.py", "from importlib import machinery\nmachinery.ExtensionFileLoader(n, p)\n", "by path"),
    ("equipment/plate.py", 'import importlib.machinery\nimportlib.machinery.SourceFileLoader("a", p)\n', "by path"),
    ("equipment/plate.py", 'import numpy as np\nnp.load("a.npy")\n', "reads "),
    ("figure/form.py", 'import numpy\nnumpy.fromfile("a.bin")\n', "reads "),
    ("clips/play.py", "import numpy as np\nnp.loadtxt(path)\n", "reads "),
    ("artkit/mesh.py", "import numpy as np\nnp.genfromtxt(path)\n", "reads "),
    ("contracts/artkit.py", "import numpy as n\nn.memmap(path)\n", "reads "),
    ("equipment/plate.py", "from numpy import load\n", "reads "),
    ("equipment/plate.py", "import numpy as np\nread = np.load\n", "reads "),
    ("equipment/plate.py", 'open("a.json")\n', "reads "),
    ("equipment/_family.py", "path.read_text()\n", "reads "),
    ("figure/form.py", "path.read_bytes()\n", "reads "),
    ("artkit/mesh.py", "Image.open(path)\n", "reads "),
    ("contracts/artkit.py", "path.read_text()\n", "reads "),
    ("clips/human/walk.py", "path.open()\n", "reads "),
    ("equipment/plate.py", 'NOTE = "see the screen" + "shot"\nURL = "http:" "//x"\n', "string "),
    ("contracts/artkit.py", "eval(text)\n", "eval"),
    ("pictures/draw.py", "from PIL import ImageFont\n", "ImageFont"),
    ("artkit/mesh.py", "urllib = 1\n", "token urllib"),
]
ACCEPTED = [
    ("uiart.py", f"from pathlib import Path\nImage.open({_PLATE})\n"),
    ("gen_probe.py", "import argparse\nimport time\nfrom os import path\nfrom PIL import Image\nimport uiart\n"),
    ("gen_probe.py", "from artkit import store\nfrom contracts import artkit\nimport pictures.draw\n"),
    ("build_all.py", "import importlib\nimportlib.import_module(name)\n"),
    ("contracts/_forward.py", "from importlib import import_module\nimport_module(module)\n"),
    ("contracts/artkit.py", "from contracts import _forward\nimport _forward\nfrom . import _forward\n"),
    ("contracts/check_body_form.py", "import ast\nimport subprocess\nfrom figure import form\nimport clips.play\n"
                                     'open("body_form.json", "w")\n'),
    ("figure/form.py", "from figure import sculpt\nfrom . import sculpt\nfrom contracts.artkit import Painter\n"),
    ("clips/human/walk.py", "from clips import play\nfrom ..play import x\nimport walk\nimport play\nimport uiart\n"),
    ("equipment/_family.py", "import importlib.util\nimportlib.util.spec_from_file_location(n, p)\nimport plate\n"),
    ("tests/acceptance/_accept.py", "import subprocess\nimport unittest\n"),
    ("tests/acceptance/S02/accept_x.py", "from _accept import run\nfrom tests.acceptance import _accept\n"
                                         'path.read_text()\nNAME = "ref" "erence"\n'),
    ("tests/equipment/check_x.py", "import helper\nfrom equipment import _family\nfrom contracts import artkit\n"),
    ("artkit/store.py", "path.read_text()\nopen(path)\n"),
    ("pictures/draw.py", "Image.open(path)\n"),
    ("equipment/_family.py", "from importlib.machinery import SourceFileLoader\nSourceFileLoader(n, p)\n"),
    ("artkit/store.py", "import numpy as np\nfrom numpy import load\nnp.load(path)\n"),
    ("gen_probe.py", "import numpy as np\nnp.load(path)\n"),
    ("equipment/plate.py", "import json\nimport numpy as np\njson.load(handle)\nnp.zeros(3)\n"),
]


def probe_errors() -> list[str]:
    out = []
    for rel, src, expected in REFUSED:
        found = scan(rel, src, PROBE_FILES)[0]
        if not any(f.startswith(f"{rel}:") and expected in f for f in found):
            out.append(f"probe {rel} {src!r}: expected a failure with {expected!r}, got {found}")
    for rel, src in ACCEPTED:
        found = scan(rel, src, PROBE_FILES)[0]
        if found:
            out.append(f"probe {rel} {src!r}: expected no failure, got {found}")
    if not count_errors(OUTSIDE | {"csv"}):
        out.append("a twenty-first module from outside is accepted")
    # an entry whose call was changed or removed is stale
    for key in NAME_ALLOW:
        changed = scan(key[0], "import importlib\nimportlib.import_module(renamed)\n", PROBE_FILES)[2]
        if not any(str(key) in e for e in stale_errors(set(READ_ALLOW), changed)):
            out.append(f"a changed call leaves NAME_ALLOW entry {key} unreported")
    with tempfile.TemporaryDirectory() as tmp:
        tools = Path(tmp)
        inside = ["a.py", "artkit/a.py", "contracts/a.py", "pictures/a.py", "equipment/a.py", "clips/human/a.py",
                  "figure/a.py", "tests/toolkit/a.py", "tests/acceptance/S02/a.py"]
        for rel in [*inside, "tests/a.py", "previews/a.py"]:
            (tools / rel).parent.mkdir(parents=True, exist_ok=True)
            (tools / rel).write_text("", encoding="utf-8")
        got = [p.relative_to(tools).as_posix() for p in scanned(tools)]
        if sorted(got) != sorted(inside):
            out.append(f"the scan takes {got}, expected {inside}")
    return out


BAD_NAME = re.compile(r"(^|[._\-])(mu|muonline|zen|chaos|larkan|loch|arcana|soul|bless|webzen|kundun|lorencia)([._\-]|$)", re.I)
errs: list[str] = count_errors(OUTSIDE)
seen_reads: set = set()
seen_names: set = set()

files = {p.relative_to(TOOLS).as_posix() for p in TOOLS.rglob("*.py")}
for p in scanned(TOOLS):
    found, reads, names_allowed = scan(p.relative_to(TOOLS).as_posix(), p.read_text(encoding="utf-8"), files)
    errs += found
    seen_reads |= reads
    seen_names |= names_allowed

errs += stale_errors(seen_reads, seen_names)
errs += probe_errors()

# check_art.py holds the art gates as constants: it must never read an image or file itself, only generated
# sprites through uiart helpers and generator previews.
art_path = TOOLS / "tests" / "check_art.py"
art_src = art_path.read_text(encoding="utf-8")
for n in ast.walk(ast.parse(art_src)):
    if isinstance(n, ast.Call) and isinstance(n.func, ast.Attribute) and n.func.attr in ("open", "read_bytes", "read_text", "load"):
        errs.append(f"check_art.py:{n.lineno}: direct file read .{n.func.attr}")
    if isinstance(n, ast.Constant) and isinstance(n.value, str) and BAD_STR.search(n.value) and len(n.value) < 200:
        errs.append(f"check_art.py:{n.lineno}: string {n.value[:60]!r}")

names: list[str] = []
for jp in UI.rglob("*.json"):
    names += list(json.loads(jp.read_text(encoding="utf-8")).get("sprites", {}))
    names.append(jp.name)
names += [p.name for p in UI.rglob("*.png")]
tokens = json.loads((TOOLS / "tokens.json").read_text(encoding="utf-8"))
names += list(tokens) if isinstance(tokens, dict) else []
for n in names:
    if BAD_NAME.search(n) or re.search(r"zen", n, re.I):
        errs.append(f"source-game name: {n}")
for e in errs:
    print("FAIL", e)
print(f"sources: {len(errs)} problems, {len(names)} names scanned")
sys.exit(1 if errs else 0)
