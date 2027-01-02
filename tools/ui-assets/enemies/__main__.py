"""`python tools/ui-assets/enemies <command> ...`: build the enemy models and their clips."""
import sys
from pathlib import Path

# run as a folder, Python puts that folder first; the forge's modules and its neighbours are one level up
sys.path[0] = str(Path(__file__).resolve().parents[1])

from enemies import cli  # noqa: E402

if __name__ == "__main__":
    sys.exit(cli.main(sys.argv[1:]))
