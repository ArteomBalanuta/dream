"""The normal gates run with numpy and Pillow only and without a network, also over what other packages generate.

The gates are the quick group of tools/dev/pygates.ps1, run by the interpreter of a temporary environment that holds
only numpy and Pillow and refuses connections. The r000 tests show on made-up data that each measure tells good from
bad.
"""
import _generation_watch as watch
from _accept import run

REQUIREMENTS = ("R000",)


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
            bare.log.unlink()
            swallowed = f"try:\n    {bad.replace('; ', chr(10) + '    ')}\nexcept Exception:\n    pass"
            code, output = watch.run([bare.python, "-I", "-c", swallowed], env=bare.env())
            assert code == 0, output
            assert kind in [line["kind"] for line in watch.records(bare.log)], f"{bad}: not noted"


def r000_a_generator_that_uses_a_package_is_found_with_its_output():
    library = "skills/s/scripts/lib.py"
    sources = {library: "from scipy import ndimage\n",
               "skills/s/designs/kept.py": "from lib import Prim\nNAME = 'Kept'\n",
               "skills/s/designs/lost.py": "import lib\nNAME = 'Lost'\n",
               "tools/plain.py": "import numpy\n",
               "tools/unnamed.py": "def build():\n    import xatlas\n"}
    outputs, problems = watch.optional_outputs(sources, ["dream/animations/kept.glb"])
    assert outputs == {"skills/s/designs/kept.py": ["dream/animations/kept.glb"], "skills/s/designs/lost.py": []}
    assert [p.split(":")[0] for p in problems] == ["skills/s/designs/lost.py", "tools/unnamed.py"], problems


run(r000_the_bare_environment_refuses_packages_and_connections,
    r000_a_generator_that_uses_a_package_is_found_with_its_output)
