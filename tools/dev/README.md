# Developer hygiene tools

Run from the repository root. Everything they write goes under `artifacts/` (gitignored).

## worktrees.ps1

```powershell
tools\dev\worktrees.ps1                      # read-only report
tools\dev\worktrees.ps1 -CleanBuildOutput    # delete build output of other worktrees
tools\dev\worktrees.ps1 -RemoveMerged [-Yes] # git worktree remove for merged, clean, unlocked worktrees
```

With no flags it changes nothing. Per worktree it prints the size of `dream/bin`, `dream/obj`, `dream.Tests/bin`, `dream.Tests/obj` and `artifacts/*-bin`, and the flags `main`, `current`, `merged` (into `-Base`, default `master`), `dirty`, `locked`, `prunable`, `fresh` (a branch with no commit of its own), `running` (a `dream.exe`, `dotnet`, MSBuild, `VBCSCompiler` or `testhost` process whose executable path or command line contains that path; a node-reuse MSBuild or compiler server often does not, so that is a best effort only), `building` (a file under `dream/obj` or `dream.Tests/obj` changed in the last 10 minutes) and `recent` (HEAD reflog, index or any tracked file changed within `-MinIdleHours`, default 6, which catches a swarm worktree that was just reset onto an integration branch), then totals.

- `-CleanBuildOutput` deletes only those build folders, and skips the main worktree, the current one, any `locked` one and any `running`, `building` or `recent` one (`-MinIdleHours`, default 6).
- `-RemoveMerged` runs `git worktree remove` without `--force`, only for worktrees that are merged (into `-Base`, with at least one commit of their own, so a fresh branch is `fresh`, not merged), clean, not locked, not `running`, `building` or `recent`, and not main or current. It asks per worktree unless `-Yes`. Git itself refuses when it should.
- It never deletes branches and never uses `git stash`.

The `recent` guard stats every tracked file until it finds a fresh one, so an idle worktree costs a second or two.

A full report over a few hundred worktrees takes a few minutes (it checks every idle worktree's tracked files for recent changes).

## test.ps1

```powershell
tools\dev\test.ps1 -Area Content|Rendering|Simulation|Net|Client|Fast|Full [-Filter x] [-TimeoutMinutes 20] [-AllowConcurrent]
```

Runs `dotnet test dream.Tests\dream.Tests.csproj` with the area's filter (`-Filter` narrows it: a bare word means `FullyQualifiedName~word`). Runs the child with `DOTNET_CLI_UI_LANGUAGE=en` so the summary parse is not localized; once `dotnet` has exited it waits at most 5 s for the pipes (a lingering MSBuild node or VBCSCompiler can hold them open) and uses the real exit code, so 124 means the deadline passed with the process still running. Refuses to start while a `testhost` runs, because concurrent suites give false failures. Streams the output live to the console and `artifacts/test-logs/<area>-<stamp>.log` (the script itself polls both pipes, so nothing is lost at the end and the summary line is always counted), kills only its own process tree on timeout (exit 124), and appends `utc,sha,area,seconds,passed,failed,skipped` to `artifacts/test-durations.csv`, then prints the last five rows for that area. Exit code 3 means it refused to start.

## pygates.ps1

```powershell
tools\dev\pygates.ps1 [-Group all|quick|golden|gallery|audio|ui|package|art|art-full] [-Python <exe>]
                      [-Throttle N] [-Since <commit>] [-LimitSeconds N] [-List] [-Root <folder>]
```

Each gate is a process of its own; logs go to `artifacts\py-gates\<gate>.log`. Exit 0 only when every gate
exits 0. `-Python` defaults to `.venv\Scripts\python.exe`, else `python`.

| Group | Runs |
|---|---|
| `golden`, `gallery`, `audio`, `package` | the one gate of that name |
| `art` | every art check marked `quick` |
| `quick` | `golden`, `gallery`, `audio`, `package` and `art` |
| `ui` | every `tools\ui-assets\tests\check_*.py`, and the checks elsewhere marked `ui` |
| `all` (default) | `quick` and `ui`; a check directly in `tests\` that is marked `quick` runs in it twice |
| `art-full` | the checks marked `quick` or `integration`, each with `--full` |

`ui` and `all` are slow: several checks rebuild whole atlases (`all` took 19 minutes wall clock on 2026-11-20).

**Art checks are found by place**, so no list is kept: `check_*.py` in `tools\ui-assets\tests`, in each folder
below it and in `tools\ui-assets\contracts`. `check_look.py` is left out. The gate's name is `art-` or `ui-`,
the folder, then the file name without `check_`.

**Marks** are lines of the check itself. `GATE = "quick"`, `"integration"` or `"ui"` says when it runs; without
one, a check directly in `tests\` is `ui` and any other is `quick`. Any other `GATE` stops the script with exit 1
and names the file. `PARTS = True` makes `art-full` ask the check for its parts (`--parts`) and run it once for
each (`--full --part <name>`), one after another, after all other gates.

**`-Since <commit>`** (`art-full` only) hands a check with parts `--changed <names>`: the assets changed since
that commit, committed or not, under `tools\ui-assets\{equipment,clips\human,figure}` and
`dream\animations\{equipment,clips\human,players,npcs}`, named by file without extension and `.drop`. With
nothing changed it hands `--changed=`.

**Time limit:** a gate of `art` or `art-full` is ended, with its children, after 300 s (`art-full`: 900 s) or
after `-LimitSeconds`, and counts as failed. **`-List`** prints the gates and their arguments and starts none.
**`-Root`** runs on another repository folder.

## acceptance.ps1

```powershell
tools\dev\acceptance.ps1 <id>... [-Python <exe>] [-WaitMinutes 10] [-List] [-Root <folder>]
```

Runs the acceptance tests of the given requirements in both languages. An id is `R` and three digits, matched
whole. A test belongs to an id when it names it:

- C#: `[AcceptanceFact("R012")]` or `[AcceptanceTheory("R012")]` on a public method below `dream.Tests\Acceptance`,
  the ids written as literals. These tests are skipped unless `DREAM_ACCEPTANCE=1`, which the script sets.
- Python: a line `REQUIREMENTS = ("R012",)` in `tools\ui-assets\tests\acceptance\**\accept_*.py`, which ends by
  calling `run(...)` of the helper `_accept.py`. No `pygates` group finds these files.

| Exit | Meaning |
|---|---|
| 0 | every id has a test, and all of them ran and passed |
| 1 | a test is red, or an id has no test (named) |
| 2 | no id, or one that is not `R` and three digits |
| 3 | another test host still runs after `-WaitMinutes`; none is ever stopped |
| 4 | the build failed, a test was skipped, or fewer tests ran than were found |

The C# tests are built without restore, so restore first. `-List` names the tests and runs nothing; `-Root`
takes the tests of another folder. `R000` is the id of the two sample tests and is no requirement. A check that
runs from a fresh checkout calls it as:

```
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File tools/dev/acceptance.ps1 -Python <python.exe> <id>...
```

## gallery.py

```powershell
python -I tools\dev\gallery.py            # writes artifacts\gallery\index.html
python -I tools\dev\gallery.py --selftest
```

Standard library only. One page with relative links, grouped: `tools/ui-assets/previews`, `dream/ui/**/*.png`, `tools/ui-assets/iso` and `terrain`, and the newest 40 `artifacts/captures/*/*.png`, each with a thumbnail, its path and its modification time. Open the page from `artifacts/gallery/`, since the links are relative.

## justfile and its helpers

`just` at the repo root lists every workflow recipe (needs just >= 1.42; `winget install --id Casey.Just -e`).
Recipes only name the tools in this folder and the documented repo tools; `DREAM_CONFIG=Release` switches the
configuration. Script exit codes pass through (`test.ps1` 3 = refused beside a testhost, 124 = timeout).

- `doctor.ps1`: read-only check of the SDK against `global.json`, just, `.venv`, running `dream.exe`/`testhost`, free disk.
- `guard.ps1`: shared checks (processes using a path, held lease files, path strictly inside the repo); with
  `-BinUnlocked` it refuses a build while a `dream.exe` runs from `dream\bin\<config>`. Never kills anything.
- `db.ps1 -Action path|backup|restore|reset`: the world database is `DREAM_DATA_DIR\player-profiles.db` when that is
  set, else `dream\bin\<config>\net10.0\config\player-profiles.db`. `backup`/`restore` call `dream --db`. `reset` refuses
  while any `.world-N.lock` or the maintenance lock is held (exit 7) or for a database outside the repo, always copies
  the database (+ `-wal`/`-shm`, hash-checked) to `artifacts\db-backups\<stamp>-reset\` first, and asks for a typed
  `reset` unless `-Yes`; `-DryRun` prints the plan.
- `clean.ps1 -Target build|bins|artifacts|all [-DryRun] [-Yes]`: `build` deletes bin/obj of both projects but keeps
  `player-profiles.db*` and `desktop-client.txt`; `bins` deletes only the side build outputs under `artifacts\`
  (`*-bin*`, `obj-*`, ...); `artifacts` deletes everything there except `db-backups\` and `test-durations.csv`. Refuses
  while a dream/testhost/dotnet/MSBuild/python process names a target; prints sizes and asks.
- `pygates.ps1`: runs the read-only Python gates as parallel processes; see its own section below.
- `package.ps1 -Rid win-x64|linux-x64|all [-Version v] [-Vcomp140 path] [-NoRestore] [-RestoreOnly]`: builds a self-contained
  client bundle (`just package-windows|package-linux|package-all`, `just run-dist`). Exports `HEAD` with `git archive` into
  `artifacts\dist-src\<sha>` (older exports are deleted), so ignored and untracked files never ship and uncommitted edits are
  left out with a warning; publishes from that export (never `dream\bin`) into `artifacts\dist\<rid>\dream-<version>-<rid>\`,
  adds `vcomp140.dll` on win-x64 (`-Vcomp140`, `DREAM_VCOMP140`, vswhere, then System32) and the bundle `README.txt` /
  `run-dream.sh`, verifies, then packs `artifacts\dist\dream-<version>-<rid>.zip|.tar.gz`. Exit 0 ok, 1 failed. Tested in
  Windows PowerShell 5.1; written for pwsh 7 on Linux too, not run there yet. See `docs/cross-platform.md`.
- `archive_bundle.py verify|pack|--selftest` (stdlib only, run with `python -I`): the required/forbidden file lists and the
  archive writer behind `package.ps1`; the tar.gz gets `dream` and `run-dream.sh` at 0755 with LF endings.
