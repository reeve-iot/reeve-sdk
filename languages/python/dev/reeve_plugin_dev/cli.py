import argparse
import sys
from pathlib import Path

from .build import build
from .errors import BuildError


def main(arguments: list[str] | None = None) -> int:
    """Runs the command `reeve-python` and returns its exit code."""
    parser = argparse.ArgumentParser(prog="reeve-python", description="Work on a Reeve plugin written in Python.")
    commands = parser.add_subparsers(dest="command", required=True)
    build_command = commands.add_parser("build", help="build the plugin for linux-x64 and linux-arm64 from its uv.lock")
    build_command.add_argument(
        "--project", type=Path, default=Path(), help="the directory of the plugin (default: the current one)"
    )
    build_command.add_argument(
        "--out", type=Path, default=Path("build"), help="the directory for the builds (default: build)"
    )
    options = parser.parse_args(arguments)
    try:
        build(options.project.resolve(), options.out.resolve())
    except BuildError as error:
        print(f"error: {error}", file=sys.stderr)
        return 1
    return 0
