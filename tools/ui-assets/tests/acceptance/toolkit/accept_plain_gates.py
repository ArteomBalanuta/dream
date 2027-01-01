"""The normal gates run with numpy and Pillow only and without a network, also over what other packages generate.

The gates are the quick group of tools/dev/pygates.ps1, run by the interpreter of a temporary environment that holds
only numpy and Pillow and refuses connections. The r000 tests show on made-up data that each measure tells good from
bad.
"""
import re
import tempfile
from pathlib import Path

import _generation_watch as watch
from _accept import run

REQUIREMENTS = ("R000", "R202", "R203", "R204", "R205")

_folder = tempfile.TemporaryDirectory(prefix="plain-gates-", ignore_cleanup_errors=True)
_ran: list = []


def _outputs() -> tuple[dict[str, list[str]], list[str]]:
    """The generators that use an optional package, what each made, and which of it is not committed."""
    outputs, problems = watch.optional_outputs(watch.tracked_sources(), watch.git("ls-files", "--", "dream", "skills",
                                                                                  "tools"))
    assert outputs or problems, "no generator uses scipy, scikit-image, xatlas or fast-simplification: nothing shown"
    return outputs, problems


def _quick_group() -> tuple[int, str, list[dict]]:
    """One run of the quick group by the bare interpreter: its exit code, its report and what the watch noted."""
    if not _ran:
        watched = [watch.REPO / file for files in _outputs()[0].values() for file in files]
        with watch.checkout_unchanged():
            bare = watch.BareGates(Path(_folder.name), watched)
            code, output = bare.quick_group()
        counted = re.search(r"(\d+) gates, (\d+) failed", output)
        assert counted and int(counted[1]) > 0, f"the quick group reported no gate (exit {code}):\n{output[-3000:]}"
        _ran.append((code, output, watch.records(bare.log)))
    return _ran[0]


def _noted(kind: str) -> list[str]:
    return sorted({line["what"] for line in _quick_group()[2] if line["kind"] == kind})


def r000_the_bare_environment_refuses_packages_and_connections():
    with watch.temporary() as folder:
        read = folder / "made_up.glb"
        read.write_bytes(b"glb")
        bare = watch.BareGates(folder, [read])
        good = f"import numpy, PIL.Image, socket; open({str(read)!r}, 'rb').close()"
        code, output = watch.run([bare.python, "-I", "-c", good], env=bare.env())
        assert code == 0, output
        assert [line["kind"] for line in watch.records(bare.log)] == ["open"]
        for bad, kind in (("import scipy", "import"),
                          ("import socket; socket.create_connection(('example.invalid', 80), 1)", "connect"),
                          ("import socket; socket.socket().connect(('192.0.2.1', 80))", "connect")):
            watch.shutil.rmtree(bare.log)
            swallowed = f"try:\n    {bad.replace('; ', chr(10) + '    ')}\nexcept Exception:\n    pass"
            code, output = watch.run([bare.python, "-I", "-c", swallowed], env=bare.env())
            assert code == 0, output
            assert kind in [line["kind"] for line in watch.records(bare.log)], f"{bad}: not noted"


def r000_a_generator_that_uses_a_package_is_found_with_its_output():
    library = "skills/s/scripts/lib.py"
    sources = {library: "from scipy import ndimage\n",
               "skills/s/designs/kept.py": "from lib import Prim\nNAME = 'KeptThing'\n",
               "skills/s/designs/lost.py": "import lib\nNAME = 'Lost'\n",
               "tools/plain.py": "import numpy\n",
               "tools/unnamed.py": "def build():\n    import xatlas\n"}
    outputs, problems = watch.optional_outputs(sources, ["dream/animations/kept_thing.glb"])
    assert outputs == {"skills/s/designs/kept.py": ["dream/animations/kept_thing.glb"], "skills/s/designs/lost.py": []}
    assert [p.split(":")[0] for p in problems] == ["skills/s/designs/lost.py", "tools/unnamed.py"], problems


def r202_the_quick_gates_pass_with_numpy_and_pillow_only():
    code, output, _ = _quick_group()
    assert not _noted("import"), f"a gate asked for {_noted('import')}"
    assert code == 0, f"the quick group ended with {code} without the other packages:\n{output[-3000:]}"


def r203_the_quick_gates_pass_without_a_network():
    code, output, _ = _quick_group()
    assert not _noted("connect"), f"a gate tried to reach {_noted('connect')}"
    assert code == 0, f"the quick group ended with {code} with connections refused:\n{output[-3000:]}"


def r204_what_uses_an_optional_package_has_its_output_committed():
    problems = _outputs()[1]
    assert not problems, problems


def r205_the_gates_check_that_output_without_the_packages():
    committed = [file for files in _outputs()[0].values() for file in files]
    assert committed, "no generator that uses an optional package has a committed output to check"
    code, output, noted = _quick_group()
    read = {line["what"] for line in noted if line["kind"] == "open"}
    unread = [file for file in committed if watch.os.path.normcase(str(watch.REPO / file)) not in read]
    assert not unread, f"no gate of the quick group reads {unread}"
    assert code == 0, f"the quick group ended with {code} without the other packages:\n{output[-3000:]}"


run(r000_the_bare_environment_refuses_packages_and_connections,
    r000_a_generator_that_uses_a_package_is_found_with_its_output,
    r202_the_quick_gates_pass_with_numpy_and_pillow_only, r203_the_quick_gates_pass_without_a_network,
    r204_what_uses_an_optional_package_has_its_output_committed,
    r205_the_gates_check_that_output_without_the_packages)
