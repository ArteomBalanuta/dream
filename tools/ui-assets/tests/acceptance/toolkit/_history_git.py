"""Reading a repository's history without changing it, and made-up repositories for the self-tests of the history
tests. Commands against the real repository only read; commit, merge and switch exist for the made-up one alone."""
import contextlib
import os
import subprocess
import tempfile
from collections.abc import Iterator
from pathlib import Path

ROOT = Path(__file__).resolve().parents[5]


def git(repo: Path, *args: str) -> str:
    # A GIT_DIR of the caller would turn every command to another repository, so none of GIT_* is passed on.
    env = {name: value for name, value in os.environ.items() if not name.startswith("GIT_")}
    env |= {"GIT_CONFIG_GLOBAL": os.devnull, "GIT_CONFIG_NOSYSTEM": "1", "GIT_AUTHOR_NAME": "made up",
            "GIT_AUTHOR_EMAIL": "made-up@example.invalid", "GIT_COMMITTER_NAME": "made up",
            "GIT_COMMITTER_EMAIL": "made-up@example.invalid"}
    done = subprocess.run(["git", "--no-optional-locks", "-C", str(repo), "-c", "core.autocrlf=false",
                           "-c", "safe.directory=*", *args], capture_output=True, env=env)
    if done.returncode != 0:
        raise RuntimeError(f"git {' '.join(args)}: exit {done.returncode}: {done.stderr.decode(errors='replace')}")
    return done.stdout.decode("utf-8")


class History:
    """The tracked files of HEAD, the commit that first added each, and which of two commits came before."""

    def __init__(self, repo: Path):
        self.repo = repo
        self.files = frozenset(git(repo, "ls-tree", "-r", "-z", "--name-only", "HEAD").split("\0")) - {""}
        # Oldest first, so the first time a path shows is the commit that brought it. Renames count as additions.
        log = git(repo, "log", "--reverse", "--topo-order", "--full-history", "--diff-merges=first-parent",
                  "--diff-filter=A", "--no-renames", "--name-only", "--format=%x01%H", "HEAD")
        self.added: dict[str, str] = {}
        for block in log.split("\x01")[1:]:
            commit, *paths = block.split("\n")
            for path in paths:
                if path:
                    self.added.setdefault(path, commit)
        self._ancestors: dict[str, frozenset[str]] = {}

    def before(self, earlier: str, later: str) -> bool:
        """Whether the file `earlier` was in the history that the commit adding `later` was made on. A file of the
        same commit, or of a branch that was merged beside it, was not."""
        first, then = self.added[earlier], self.added[later]
        if then not in self._ancestors:
            self._ancestors[then] = frozenset(git(self.repo, "rev-list", then).split())
        return first != then and first in self._ancestors[then]


class MadeUp:
    """A small repository in a temporary folder."""

    def __init__(self, folder: Path):
        self.root = folder
        git(folder, "init", "-q", "-b", "main")
        self.commit({"start.txt": "start"})

    def write(self, files: dict[str, object]) -> None:
        for path, content in files.items():
            target = self.root / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(content if isinstance(content, bytes) else str(content).encode("utf-8"))

    def commit(self, files: dict[str, object]) -> None:
        self.write(files)
        git(self.root, "add", "-A")
        git(self.root, "commit", "-q", "--allow-empty", "-m", "step")

    def branch(self, name: str) -> None:
        git(self.root, "switch", "-q", "-c", name)

    def switch(self, name: str) -> None:
        git(self.root, "switch", "-q", name)

    def merge(self, name: str) -> None:
        git(self.root, "merge", "-q", "--no-ff", "-m", "merge", name)


@contextlib.contextmanager
def made_up() -> Iterator[MadeUp]:
    with tempfile.TemporaryDirectory(prefix="dream-history-", ignore_cleanup_errors=True) as folder:
        yield MadeUp(Path(folder))
