"""What the new art adds to a bundle: the files the project copies to its output, uncompressed, which is stricter
than the archive that ships."""
import re
from pathlib import Path

from _accept import run
from _history_git import ROOT, git, made_up

REQUIREMENTS = ("R000", "R264")

BASE = "1fbfac0d"
# R264 gives 60 MB. A MB is 1,000,000 bytes, as the locked clip_format.json reads D-12's 4 MB for clips.
LIMIT = 60_000_000


def copied(project: str) -> tuple[list[str], list[str]]:
    """The paths below dream/ that the project file copies to its output, and those it keeps out. An entry that ends
    in a slash is a whole folder."""
    def paths(names: str) -> list[str]:
        return [n.replace("\\", "/").split("*")[0] for n in names.split(";") if n and "$(" not in n]

    project = re.sub(r"<!--.*?-->", "", project, flags=re.S)
    ships, kept_out = [], []
    for names in re.findall(r"<(?:None|Content)\s+Remove=\"([^\"]*)\"", project):
        kept_out += paths(names)
    for names, body in re.findall(r"<(?:None|Content)\s+(?:Update|Include)=\"([^\"]*)\"[^>]*?(?<!/)>(.*?)</(?:None|Content)>",
                                  project, flags=re.S):
        how = re.search(r"<CopyToOutputDirectory>(\w+)<", body)
        if how:
            (kept_out if how[1] == "Never" else ships).extend(paths(names))
    return ships, kept_out


def shipped(sizes: dict[str, int], ships: list[str], kept_out: list[str]) -> dict[str, int]:
    def among(path: str, entries: list[str]) -> bool:
        return any(path.startswith(e) if e.endswith("/") else path == e for e in entries)

    ships, kept_out = ["dream/" + e for e in ships], ["dream/" + e for e in kept_out]
    return {p: s for p, s in sizes.items() if among(p, ships) and not among(p, kept_out)}


def sizes_at(repo: Path, commit: str) -> dict[str, int]:
    listed = git(repo, "ls-tree", "-r", "-l", "-z", commit, "--", "dream").split("\0")
    return {line.split("\t", 1)[1]: int(line.split()[3]) for line in listed if line}


def sizes_now(repo: Path) -> dict[str, int]:
    """HEAD, and over it what the working tree changes or adds: a build copies the files as they lie."""
    sizes = sizes_at(repo, "HEAD")
    changed = git(repo, "status", "--porcelain", "-z", "--no-renames", "--untracked-files=all", "--", "dream")
    for entry in changed.split("\0"):
        if entry:
            path = entry[3:]
            if (repo / path).is_file():
                sizes[path] = (repo / path).stat().st_size
            else:
                sizes.pop(path, None)
    return sizes


def growth(repo: Path, base: str) -> tuple[int, list[tuple[int, str]]]:
    """The bytes that shipped files gained since `base`, and each gain. What got smaller or went does not count."""
    ships, kept_out = copied((repo / "dream" / "dream.csproj").read_text(encoding="utf-8-sig"))
    before = shipped(sizes_at(repo, base), ships, kept_out)
    now = shipped(sizes_now(repo), ships, kept_out)
    assert before and now, f"no shipped file found: {len(before)} at {base}, {len(now)} now; folders {ships}"
    gains = sorted(((size - before.get(path, 0), path) for path, size in now.items() if size > before.get(path, 0)),
                   reverse=True)
    return sum(gain for gain, _ in gains), gains


def r264_what_ships_grew_by_no_more_than_the_limit():
    total, gains = growth(ROOT, BASE)
    largest = "".join(f"\n  {gain} {path}" for gain, path in gains[:10])
    print(f"R264: shipped files gained {total} bytes since {BASE}, limit {LIMIT}{largest}")
    assert total <= LIMIT, f"R264: new and grown files add {total} bytes to a bundle, limit {LIMIT}{largest}"


# The measure, shown on made-up repositories -------------------------------------------------

PROJECT = """<Project><ItemGroup>
  <!-- <None Update="notes\\**\\*"><CopyToOutputDirectory>Always</CopyToOutputDirectory></None> -->
  <None Remove="animations\\tool\\**" />
  <None Include="$(Pkg)\\native.dll" Link="native.dll" CopyToOutputDirectory="PreserveNewest" />
  <None Update="animations\\**\\*;ui\\**\\*"><CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory></None>
  <None Update="ui\\mask.png"><CopyToOutputDirectory>Never</CopyToOutputDirectory></None>
</ItemGroup></Project>"""


def r000_only_gains_of_copied_files_are_counted():
    with made_up() as repo:
        repo.commit({"dream/dream.csproj": PROJECT, "dream/animations/old.glb": b"x" * 100,
                     "dream/ui/shrinks.png": b"x" * 50})
        base = git(repo.root, "rev-parse", "HEAD").strip()
        repo.commit({"dream/animations/old.glb": b"x" * 130, "dream/animations/new.glb": b"x" * 7,
                     "dream/ui/shrinks.png": b"x" * 10, "dream/ui/mask.png": b"x" * 500,
                     "dream/animations/tool/big.bin": b"x" * 500, "dream/notes/n.txt": b"x" * 500})
        total, gains = growth(repo.root, base)
        assert total == 37, gains


def r000_growth_over_the_limit_is_seen_before_and_after_a_commit():
    with made_up() as repo:
        repo.commit({"dream/dream.csproj": PROJECT, "dream/ui/a.png": b"a"})
        base = git(repo.root, "rev-parse", "HEAD").strip()
        repo.write({"dream/animations/huge.glb": bytes(LIMIT + 1)})
        assert growth(repo.root, base)[0] > LIMIT
        repo.commit({})
        assert growth(repo.root, base)[0] > LIMIT


def r000_a_project_that_copies_nothing_is_not_a_pass():
    with made_up() as repo:
        repo.commit({"dream/dream.csproj": "<Project />", "dream/ui/a.png": b"a"})
        try:
            growth(repo.root, "HEAD")
        except AssertionError:
            return
        raise AssertionError("an empty set of shipped files passed")


run(r264_what_ships_grew_by_no_more_than_the_limit, r000_only_gains_of_copied_files_are_counted, r000_growth_over_the_limit_is_seen_before_and_after_a_commit,
    r000_a_project_that_copies_nothing_is_not_a_pass)
