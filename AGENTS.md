# AGENTS.md

This file is for future Codex/LLM agents working in this repository. It defines how to work safely and effectively in `dream` without rediscovering the same repo context every session.

## Project Snapshot

- `dream` is a C# `.NET 10` (`net10.0`, SDK pinned in `global.json`) desktop project with a dedicated-server mode (`--server`).
- It uses OpenTK for windowing and OpenGL rendering.
- It uses BulletSharp for physics.
- It uses ImGui.NET for HUD/UI overlay rendering.
- Runtime assets include GLSL shaders, textures, fonts, and glTF model content.

## Required First Reads

- Read [README.md](README.md) first.
- Read the relevant files under [docs](/G:/workspace/projects/dream/docs) for the subsystem you are touching, and the matching skill from Capabilities At A Glance.
- Read [docs/ledger/README.md](/G:/workspace/projects/dream/docs/ledger/README.md) before creating or changing ledger records.
- Read relevant current files in [docs/ledger/specs](/G:/workspace/projects/dream/docs/ledger/specs), [docs/ledger/plans](/G:/workspace/projects/dream/docs/ledger/plans), [docs/ledger/decisions](/G:/workspace/projects/dream/docs/ledger/decisions), and [docs/ledger/work-log](/G:/workspace/projects/dream/docs/ledger/work-log) when the task overlaps prior work.

## Capabilities At A Glance

Check this table before writing a new tool or script: most "can an agent see, stage, measure or check X?" questions
already have an answer here. Each `skills/<name>/SKILL.md` is the procedure; read it before using that capability.

| You want to | Use | Where it is documented |
| --- | --- | --- |
| See a change in the real game (PNG screenshots, unattended, parallel runs) | `skills/capturing-dream-screenshots/scripts/capture.ps1` (`DREAM_HUD_CAPTURE`; `-FromSource`, `-DataDir`, `-Seed`, `-Serial`; exit 0/1/2/3/4) | `capturing-dream-screenshots` skill, `docs/configuration.md` (HUD (classic and ImGui), Capture traps) |
| Show gear, a set or a held moment on the player | `wear:`, `act:` and `crowd:` capture steps | `docs/configuration.md` (Capture steps `wear:`, `act:` and `crowd:`) |
| See an item, set or clip without the game | `python tools/ui-assets/pictures item <visual id>` | `tools/ui-assets/contracts/picture_tool.md` |
| Stage the world (spawn enemies, give items, teleport, clear, heal, set hp/mana) | `/dev <sub>[; <sub>...]` chat command, or the `dev:` capture step; loopback and dev-commands-allowed only | `docs/configuration.md` (Dev commands) |
| Force a time of day for a look | `tod:<hours>` or `tod:off` capture step (client-only visual); `/dev tod <time>` or `dev:tod:<time>` jumps the real world clock forward for everyone | `docs/configuration.md` (Capture steps `dev:` and `tod:`) |
| Catch visual regressions | `tools/golden/run.ps1 -Scene all [-FromSource]` (median baselines, per-step noise, pixel/tone/block checks) | `tools/golden/README.md` |
| Run the narrowest test tier | `tools/dev/test.ps1 -Area <tier>` (Content, Rendering, Simulation, Net, Client, Fast, Full) | `tools/dev/README.md`, `docs/build-and-run.md` |
| Check content JSON in under a second | `dream.exe --validate-content` (exit 0/1/8) | `docs/configuration.md` (Content validation) |
| Isolate a run's database and edited assets | `DREAM_DATA_DIR=<dir>`, `DREAM_ASSET_ROOT=<repo>\dream` | `docs/configuration.md` (Run directories) |
| Generate or change art (props, characters, clips, terrain, icons, HUD) | `tools/ui-assets/gen_*.py` + `tests/check_*.py` gates | `generating-dream-assets` skill, `tools/ui-assets/README.md` |
| Add a particle or trail effect | `gen_particles.py` cell + `FxSimulation` spawn + `FxEventBridge` trigger | `adding-dream-effects` skill |
| Add or retune a combat skill (cost, timing, hit window, clip, effect, icon) | Cleave is the worked reference | `adding-dream-combat-skills` skill |
| Change terrain material distribution | noise-driven blending | `blending-dream-terrain-materials` skill |
| Profile multiplayer, run server + clients, load tests | `skills/profiling-dream-multiplayer/scripts` | `profiling-dream-multiplayer` skill |
| Inspect or repair persistent state | SQLite DDL + live DB scripts | `updating-dream-persistence-state` skill, `docs/server-persistence-ddl.md` |
| Check that shaders compile | `ShaderCompileTests` (hidden GL context; `DREAM_GL_TESTS=0` skips) | `docs/configuration.md` (Test And Load Harness Variables) |
| Browse all generated art and recent captures | `python -I tools/dev/gallery.py` -> `artifacts/gallery/index.html` | `tools/dev/README.md` |
| Report worktrees and their build output | `tools/dev/worktrees.ps1` (read-only without flags) | `tools/dev/README.md` |
| Run a common workflow by name (build, run, test tier, gates, captures, DB reset/backup, clean) | `just` (lists recipes); guarded helpers `tools/dev/db.ps1`, `clean.ps1`, `pygates.ps1`, `doctor.ps1` | `justfile`, `tools/dev/README.md` |
| Build a shareable client bundle (self-contained win-x64 .zip / linux-x64 .tar.gz, no SDK needed) | `just package-windows`, `just package-linux`, `just package-all` (`tools/dev/package.ps1`, `archive_bundle.py`); `just run-dist` | `docs/cross-platform.md`, `tools/dev/README.md` |
| Write a new repo skill | conventions and validation | `creating-dream-skills` skill |

Deliberately not built yet: live hot reload of content, a scripted bot client, `/dev god`.

## Rules Learned The Hard Way

- **Look, do not guess.** A green suite does not show a sword pointing at the sky or a trail above the head. Any
  visual change gets a capture (and the golden run when a staged scene covers it) before it is called done.
- **Render colours are albedo.** Output is albedo times a gain of about 2.17. The world pass ends in a soft shoulder
  with its knee at 0.80. Keep lit catalogue and generator colours at or below 0.40 per channel all the same. Unlit
  additive effects are exempt.
- **One test suite at a time.** Concurrent `testhost` runs produce false failures; `test.ps1` refuses to start
  beside one (exit 3). Never trust an exit code that went through a pipe to `tail`.
- **Never `git stash`.** The stash stack is shared by every worktree, so parallel agents take each other's work. Use
  a WIP commit.
- **Worktrees start from `master`.** A swarm worktree must be reset onto its integration branch before work starts.
  Build output stays inside the worktree (`/p:BaseOutputPath=artifacts/verify-bin/`), never redirected outside it.
- **Never kill the user's `dream.exe`.** Build to another output folder instead.
- **Derive, do not restate.** Constants shared between server, animation, effect and generator live once in C#;
  Python generators repeat them only where a C# test pins the generated output to the constant. Every new gate gets a
  synthetic negative proving it can fail.
- **Review the whole combined diff after parallel fixes.** Workstreams that pass alone can reopen each other's bugs.

## Workflow

1. Understand the request.
2. Read the relevant project docs and source files.
3. Consult relevant ledger entries.
4. Make a small plan before editing when the task is non-trivial.
5. Implement with minimal unrelated change.
6. Verify what changed.
7. Update docs and ledger records when the task changes project knowledge or workflow history.

## Team Workflow

Non-trivial features and refactors run as a small team with five roles. Claude Code defines them as subagents in `.claude/agents/` and starts them from `CLAUDE.md`; other agents follow the same roles and hand-offs.

| Role | Does | Never |
| --- | --- | --- |
| `architect` | Explores the code and writes the plan: the goal, the files to change, 1–3 workstreams that each own distinct files, the contracts shared between them, a merge order, a test approach and open questions. | Edits files. |
| `implementer` | Builds one workstream in its own git worktree and branch, touching only that workstream's files. Builds and tests after each step, then commits on its own branch and reports branch, changes, commands and results. | Pushes, merges, rebases onto `master`, deletes branches, or weakens or deletes tests. |
| `integrator` | Creates `integrate/<feature>` from the base branch and merges the workstream branches in the planned order, building after each merge. Resolves conflicts by keeping both sides' intent and the shared contracts, then runs the full suite. | Pushes or merges into `master`. Guesses at a real design conflict; it reports one instead. |
| `tester` | Adds happy-path, edge-case and regression tests in the repo's xUnit style, runs them, and finds the root cause of failures. | Edits production code, or skips or loosens assertions. |
| `reviewer` | Reviews the diff for correctness, tests and maintainability, and reports **Must fix**, **Should fix** and **Nit** findings with `file:line`. | Edits code or invents issues. |

Flow:

1. **Plan:** the architect writes the plan. It goes in `docs/ledger/plans/YYYY-MM-DD-topic.md` when the work is substantial (see Ledger Policy).
2. **Build:** one implementer per workstream, all started together.
3. **Integrate:** the integrator merges the branches in the planned order.
4. **Verify:** the tester and reviewer run in parallel on the integration branch.
5. **Fix loop:** "Must fix" findings or failing tests go back to an implementer, then the integrate and verify steps run again. Stop after two loops and ask the user.
6. **Hand off:** summarize the integration branch, what changed, and the test and review results, and add the work-log entry. The user pushes and merges into `master`.

For small changes (one or two files), skip the architect and use a single implementer. Workstreams must not share files; if one workstream needs another's file, the implementer stops and reports it.

## Repo-Specific Constraints

- Runtime assets (shaders, models, fonts, config) resolve from the application output folder through `AssetPaths` (`AppContext.BaseDirectory`); no source file hardcodes an absolute Windows path. Keep it that way.
- `dream/dream.sln` lists only the `dream` project, not `dream.Tests`. Build and test the projects by path, as in Verification.
- `dotnet build dream\dream.csproj` currently succeeds with warnings; do not describe the build as warning-free.
- Documentation and ledger updates are part of the work when they are needed to keep project knowledge accurate.
- Do not silently rewrite historical ledger records unless the task explicitly requires it.

## Editing Rules

- Follow existing repo patterns in code and docs.
- Avoid unrelated refactors.
- Keep documentation aligned with meaningful project changes.
- Prefer factual updates over aspirational rewrites.
- Preserve process history when editing specs, plans, decisions, or work logs.

## Verification

- For C# project changes, run `dotnet build dream\dream.csproj` and `dotnet test dream.Tests\dream.Tests.csproj`.
- `tools/dev/test.ps1 -Area Content|Rendering|Simulation|Net|Client|Fast|Full` runs one test tier with a watchdog, refuses to start beside another `testhost`, tees the log to `artifacts/test-logs/` and records durations in `artifacts/test-durations.csv`. Use the narrowest area that covers the change.
- For content JSON changes, `dream --validate-content` (from the build output) checks the content files, the formula probe and missing sprites in well under a second without a window or database; exit 0 ok, 1 usage, 8 invalid (see `docs/configuration.md`, Content validation).
- From Git Bash, prefix those commands with `MSYS_NO_PATHCONV=1` so `/p:` switches are not rewritten as paths.
- A running `dream.exe` locks `dream\bin` and fails the build's copy step. Do not kill a user's game process. Build and test with `/p:BaseOutputPath=artifacts/verify-bin/` instead. The output must stay inside the repo, because repo-relative tests find the root from their output folder.
- For visual changes, capture the result (`capturing-dream-screenshots`) and, when a golden scene covers it, run `tools/golden/run.ps1 -Scene all`; exit 0 only when every scene passes.
- For multiplayer or performance changes, the harness in `skills/profiling-dream-multiplayer` runs a dedicated server plus desktop clients and writes `logs/perf-run-*`. Pass `-NoStopExisting` so it does not stop running `dream.exe` processes, and `-SkipBuild -Exe <path to a dream.exe built elsewhere>` to profile a build from another output folder. The headless load tests (`DREAM_LOAD_TEST=1`) are described in the same skill.
- For documentation-only changes, verify file paths, links, and referenced names.
- Report exactly what you verified.

## Ledger Policy

- Use `docs/ledger/analysis/` for investigations, audits, and exploratory notes.
- Use `docs/ledger/specs/` for approved design intent.
- Use `docs/ledger/plans/` for execution-ready plans.
- Use `docs/ledger/decisions/` for durable technical or process choices.
- Use `docs/ledger/work-log/` for dated records of completed work.
