"""R266: the agents that build do not open the game's window.

Reads every gate, check and test of the checkout and looks for one that starts the game, a capture or a golden
run. It starts nothing. Naming a launcher in a message, or reading its file, is not starting it.
"""
import ast
import re

from _accept import run

from _builds_run import ROOT

REQUIREMENTS = ("R266",)

# The game, the capture script, the golden run, the profiling harness and the recipes that start one of them.
TARGET = re.compile(r"capture\.ps1|(?<![\w-])run\.ps1|launch-and-summarize\.ps1|\bdream\.(?:exe|dll)\b"
                    r"|\b(?:dotnet run|just (?:run|client|server|capture|golden|perf))\b", re.I)
RECIPES = {"run", "client", "server", "capture", "golden", "perf"}
# The names of calls that start a process, run_command being the helper of the tests beside this file.
STARTERS = {"run", "Popen", "call", "check_call", "check_output", "system", "startfile", "execv", "execvp",
            "spawnv", "spawnl", "run_command"}


def names_the_game(words: list) -> bool:
    lowered = {w.lower() for w in words}
    return (any(TARGET.search(w) for w in words) or {"dotnet", "run"} <= lowered
            or ("just" in lowered and bool(RECIPES & lowered)))


def python_starts(source: str) -> list:
    """The lines of the calls that start the game, following the variables named in the call."""
    tree = ast.parse(source)
    assigned: dict = {}
    for node in ast.walk(tree):
        if isinstance(node, (ast.Assign, ast.AnnAssign, ast.AugAssign)) and node.value is not None:
            for target in node.targets if isinstance(node, ast.Assign) else [node.target]:
                if isinstance(target, ast.Name):
                    assigned.setdefault(target.id, []).append(node.value)

    def words(node: ast.AST, seen: set) -> list:
        out = []
        for child in ast.walk(node):
            if isinstance(child, ast.Constant) and isinstance(child.value, str):
                out.append(child.value)
            elif isinstance(child, ast.Name) and child.id not in seen:
                seen.add(child.id)
                for value in assigned.get(child.id, []):
                    out += words(value, seen)
        return out

    lines = []
    for node in ast.walk(tree):
        if isinstance(node, ast.Call):
            name = getattr(node.func, "attr", getattr(node.func, "id", None))
            arguments = [*node.args, *(k.value for k in node.keywords)]
            if name in STARTERS and names_the_game([w for a in arguments for w in words(a, set())]):
                lines.append(node.lineno)
    return sorted(lines)


def powershell_starts(source: str) -> list:
    """A gate script has no reason to name a launcher outside its comments."""
    code = re.sub(r"<#.*?#>", lambda m: "\n" * m.group(0).count("\n"), source, flags=re.S)
    return [number for number, line in enumerate(code.splitlines(), 1)
            if not line.lstrip().startswith("#") and TARGET.search(line)]


CSHARP_TOKEN = re.compile(r'"""[\s\S]*?"""|@"(?:""|[^"])*"|"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])+\''
                          r'|//[^\n]*|/\*[\s\S]*?\*/')
CSHARP_STRING = re.compile(r'"((?:\\.|[^"\\\n])*)"')
# What names the program a process is started from.
CSHARP_START = re.compile(r"\bProcessStartInfo\b\s*\(|\bProcess\.Start\s*\(|\bArgumentList\.Add(?:Range)?\s*\("
                          r"|\.(?:FileName|Arguments)\s*=(?!=)")


def csharp_starts(source: str) -> list:
    """The lines that construct the game or start a process on it, following the variables named there."""
    def blank(match: re.Match, strings: bool) -> str:
        text = match.group(0)
        if text.startswith("/"):
            return re.sub(r"[^\n]", " ", text)
        return re.sub(r"[^\n]", "_", text) if strings else text

    code = CSHARP_TOKEN.sub(lambda m: blank(m, False), source)    # without comments
    shape = CSHARP_TOKEN.sub(lambda m: blank(m, True), source)    # without comments and literals

    def expression(begin: int) -> str:
        """From `begin` to the end of the statement, or of the bracket that opened before it."""
        depth = 0
        for at in range(begin, len(shape)):
            if shape[at] in "([{":
                depth += 1
            elif shape[at] in ")]}":
                depth -= 1
                if depth < 0:
                    return code[begin:at]
            elif shape[at] == ";" and depth <= 0:
                return code[begin:at]
        return code[begin:]

    def words(text: str, seen: set) -> list:
        out = CSHARP_STRING.findall(text)
        for name in re.findall(r"\b[a-z_]\w*\b", CSHARP_STRING.sub(" ", text)):
            if name in seen:
                continue
            seen.add(name)
            for found in re.finditer(rf"(?<![\w.]){name}\s*=(?![=>])", shape):
                out += words(expression(found.end()), seen)
        return out

    lines = [shape.count("\n", 0, m.start()) + 1
             for m in re.finditer(r"\bnew\s+(?:[\w.]+\.)?Game\s*\(", shape)]
    for found in CSHARP_START.finditer(shape):
        begin = found.end() - 1 if found.group(0).endswith("(") else found.end()
        if names_the_game(words(expression(begin), set())):
            lines.append(shape.count("\n", 0, found.start()) + 1)
    return sorted(set(lines))


def gates_checks_and_tests() -> dict:
    """What a building agent runs, by kind: each with the function that reads it."""
    tools = ROOT / "tools"
    assets = tools / "ui-assets"
    return {
        "gate scripts": ([tools / "dev" / n for n in ("pygates.ps1", "test.ps1", "acceptance.ps1")],
                         powershell_starts),
        "Python gates": ([tools / "dev" / "gallery.py", tools / "dev" / "archive_bundle.py",
                          tools / "audio" / "build_all.py", *(tools / "golden").rglob("*.py")], python_starts),
        "checks": (sorted({*(assets / "tests").rglob("check_*.py"), *(assets / "contracts").glob("check_*.py")}),
                   python_starts),
        "Python acceptance tests": (sorted((assets / "tests" / "acceptance").rglob("*.py")), python_starts),
        "C# tests": (sorted(p for p in (ROOT / "dream.Tests").rglob("*.cs")
                            if not {"bin", "obj"} & set(p.relative_to(ROOT).parts)), csharp_starts),
    }


def r000_a_start_is_seen_and_a_mention_is_not():
    bad_python = [
        "subprocess.run(['powershell.exe', '-File', 'tools/golden/run.ps1'])",
        "script = ROOT / 'skills' / 'capture.ps1'\ncommand = ['powershell', str(script)]\nsubprocess.Popen(command)",
        "os.system('dotnet run --project dream/dream.csproj')",
        "subprocess.check_call(['dotnet', 'run'])",
        "run_command(['just', 'golden'], 60)",
        "os.startfile(folder / 'dream.exe')",
    ]
    good_python = [
        "print('the user runs tools/golden/run.ps1')",
        "assert (ROOT / 'capture.ps1').is_file()",
        "subprocess.run(['dotnet', 'build', 'dream/dream.csproj'])",
        "subprocess.run(['powershell.exe', '-File', 'tools/dev/pygates.ps1'])",
        "def run(*tests): pass\nrun(first, second)",
    ]
    bad_csharp = [
        'using var game = new Game(version);',
        'Process.Start("powershell", "-File tools\\\\golden\\\\run.ps1");',
        'var exe = Path.Combine(bin, "dream.exe");\nvar psi = new ProcessStartInfo(exe);\nProcess.Start(psi);',
        'psi.FileName = "dotnet";\npsi.ArgumentList.Add("dream.dll");',
    ]
    good_csharp = [
        '// Process.Start("dream.exe");\nvar source = "using var game = new Game(version);";',
        'string path = Path.Combine(dir, "capture.ps1");\nvar psi = new ProcessStartInfo("powershell", ["-Command", '
        '"parse"]);\npsi.Environment["CAPTURE_PS1"] = path;\nusing var p = Process.Start(psi);',
        'var window = new GameWindowTitleBuilder();',
    ]
    bad_powershell = ["& .\\tools\\golden\\run.ps1 -Scene all", "Start-Process dream.exe", "dotnet run --project x"]
    good_powershell = ["# run.ps1 is the user's to run", "<#\ncapture.ps1\n#>\nWrite-Host 'ok'",
                       "& .\\tools\\dev\\test.ps1 -Area Fast"]
    for read, bad, good in ((python_starts, bad_python, good_python), (csharp_starts, bad_csharp, good_csharp),
                            (powershell_starts, bad_powershell, good_powershell)):
        for source in bad:
            assert read(source), f"{read.__name__} does not see {source!r}"
        for source in good:
            assert not read(source), f"{read.__name__} takes this for a start: {source!r}"


def r266_no_gate_check_or_test_starts_the_game():
    starts = []
    for kind, (files, read) in gates_checks_and_tests().items():
        assert files and all(f.is_file() for f in files), f"{kind}: {len(files)} files, some not there"
        for path in files:
            for line in read(path.read_text(encoding="utf-8-sig")):
                starts.append(f"{path.relative_to(ROOT).as_posix()}:{line}")
        print(f"{kind}: {len(files)} files read")
    assert not starts, "these start the game, a capture or a golden run:\n" + "\n".join(starts)


run(r000_a_start_is_seen_and_a_mention_is_not, r266_no_gate_check_or_test_starts_the_game)
