"""Run road join evidence against an existing XCITY_CAPTURE_PREVIEW Player."""

import argparse
import csv
from pathlib import Path
import subprocess
import sys
import tempfile


CASES = (
    "avenue-oblique",
    "oneway-body",
    "highway-merge",
    "roundabout-small",
    "overpass",
    "at-grade-control",
)
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"


def run_case(player, folder, name, timeout):
    folder.mkdir()
    graphics = ["-force-glcore", "-force-gfx-direct"] if sys.platform == "linux" else []
    with (folder / "launch.log").open("wb") as launch_log:
        try:
            process = subprocess.run(
                [str(player), *graphics, "-screen-fullscreen", "0", "-screen-width", "2000",
                 "-screen-height", "923", "-logFile", str(folder / "player.log"),
                 "-xcityPreview", str(folder), "-xcityRoadJoinEvidence", name],
                cwd=player.parent, stdout=launch_log, stderr=subprocess.STDOUT,
                timeout=timeout, check=False,
            )
        except subprocess.TimeoutExpired:
            return "FAIL", f"Player timed out after {timeout}s"
        except OSError as error:
            return "FAIL", str(error)

    report = folder / "evidence.txt"
    lines = report.read_text(encoding="utf-8").splitlines() if report.is_file() else []
    if process.returncode != 0 or not lines or lines[-1] != "PASS":
        reason = next((line for line in reversed(lines) if line.startswith("FAIL ")),
                      "Player did not write PASS")
        return "FAIL", f"exit={process.returncode}: {reason}"
    if lines[0] != f"case={name}":
        return "FAIL", "Player reported a different case"
    for phase in ("before", "preview", "commit"):
        image = folder / f"{phase}.png"
        if not image.is_file():
            return "FAIL", f"Missing {image.name}"
        with image.open("rb") as stream:
            if stream.read(len(PNG_SIGNATURE)) != PNG_SIGNATURE or image.stat().st_size <= len(PNG_SIGNATURE):
                return "FAIL", f"Invalid {image.name}"
    vehicles = list(folder.glob("vehicle-*.csv"))
    pedestrians = list(folder.glob("pedestrian-*.csv"))
    if not vehicles:
        return "FAIL", "Missing vehicle trace"
    if name != "highway-merge" and not pedestrians:
        return "FAIL", "Missing pedestrian trace"
    for trace in vehicles + pedestrians:
        with trace.open(encoding="utf-8") as stream:
            if stream.readline().strip() != "seconds,x,y,z" or not stream.readline() or not stream.readline():
                return "FAIL", f"Incomplete {trace.name}"
    return "PASS", ""


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player", type=Path)
    parser.add_argument("--out", type=Path, required=True, help="Parent directory for a fresh run")
    parser.add_argument("--case", choices=CASES, action="append", help="Repeat to select several cases")
    parser.add_argument("--timeout", type=int, default=180, help="Seconds per case")
    args = parser.parse_args()
    player = args.player.resolve()
    if not player.is_file():
        parser.error(f"Player does not exist: {player}")
    if args.timeout <= 0:
        parser.error("--timeout must be positive")
    args.out.mkdir(parents=True, exist_ok=True)
    output = Path(tempfile.mkdtemp(prefix="road-join-", dir=args.out.resolve()))
    print(f"Artifacts: {output}", flush=True)
    passed = True
    with (output / "summary.csv").open("w", newline="", encoding="utf-8") as summary:
        writer = csv.writer(summary)
        writer.writerow(("case", "status", "detail"))
        for name in dict.fromkeys(args.case or CASES):
            status, detail = run_case(player, output / name, name, args.timeout)
            writer.writerow((name, status, detail))
            summary.flush()
            print(f"{status} {name} {detail}".rstrip(), flush=True)
            passed = passed and status == "PASS"
    return 0 if passed else 1


if __name__ == "__main__":
    raise SystemExit(main())
