"""R011: after every slice the game builds. Compiles the game anew from the restored checkout."""
from _accept import Skip, run

from _builds_run import ROOT, checkout_left_alone, run_command, tail

REQUIREMENTS = ("R011",)


def r011_the_game_builds():
    if not (ROOT / "dream" / "obj" / "project.assets.json").is_file():
        raise Skip("the project is not restored (dream-gate setup)")
    with checkout_left_alone():
        # --no-incremental: an output left over from an earlier state of the sources proves nothing.
        code, output = run_command(["dotnet", "build", "dream/dream.csproj", "--no-restore", "--no-incremental",
                                    "-v", "minimal", "-clp:ErrorsOnly;Summary"], 900)
    assert code == 0 and "Build succeeded" in output, f"dotnet build ended with {code}:\n{tail(output)}"


run(r011_the_game_builds)
