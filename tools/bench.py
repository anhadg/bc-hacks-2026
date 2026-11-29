#!/usr/bin/env python3
"""Multi-seed benchmark runner for the Heat controller.

For each difficulty and seed: generate a scenario with the organizers' benchmark.py,
run a controller on it, evaluate with the official evaluator, and run our strict
checker. Prints a summary table and saves it to docs/results/<label>.md.

Examples:
    python tools/bench.py --label m2                  # our controller, tuning seeds 1-10
    python tools/bench.py --label baseline --baseline # organizers' sample controller
    python tools/bench.py --label m6 --holdout        # holdout seeds 101-110
    python tools/bench.py --seeds 1-3 --no-build
"""
from __future__ import annotations

import argparse
import filecmp
import json
import statistics
import subprocess
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import strict_check  # noqa: E402

ROOT = Path(__file__).resolve().parent.parent
BENCH_DIR = ROOT / "package" / "bench" / "autonomous_control_benchmark" / "autonomous_control_benchmark"
BENCHMARK = BENCH_DIR / "benchmark.py"
CONFIG = BENCH_DIR / "interface_config.json"
SAMPLE = BENCH_DIR / "sample_controller.py"
PROJECT = ROOT / "src" / "HeatController" / "HeatController.csproj"
DLL = ROOT / "src" / "HeatController" / "bin" / "Release" / "net8.0" / "HeatController.dll"
RUNS = ROOT / "runs"
RESULTS = ROOT / "docs" / "results"
CATEGORIES = ["target_selection", "drivetrain_control", "launcher_tracking",
              "firing_decisions", "safety_compliance", "robustness_execution"]
SHORT = {"target_selection": "select", "drivetrain_control": "drive", "launcher_tracking": "aim",
         "firing_decisions": "fire", "safety_compliance": "safety", "robustness_execution": "robust"}


def parse_seeds(text):
    seeds = []
    for part in text.split(","):
        if "-" in part:
            lo, hi = part.split("-")
            seeds.extend(range(int(lo), int(hi) + 1))
        elif part:
            seeds.append(int(part))
    return seeds


def py(*args, quiet=True):
    """Run benchmark.py (isolated mode) and raise on failure."""
    out = subprocess.run([sys.executable, "-I", str(BENCHMARK), *map(str, args)],
                         capture_output=quiet, text=True)
    if out.returncode != 0:
        raise RuntimeError(f"benchmark.py {args[0]} failed:\n{out.stdout}\n{out.stderr}")


def scenario(difficulty, seed, duration):
    """Generate (once) and return paths for a scenario."""
    tag = f"{difficulty}_{seed}" + (f"_d{duration:g}" if duration else "")
    folder = RUNS / "scenarios" / tag
    obs, truth = folder / "observations.csv", folder / "ground_truth.csv"
    if not obs.exists() or not truth.exists():
        folder.mkdir(parents=True, exist_ok=True)
        extra = ["--duration", duration] if duration else []
        py("generate", "--config", CONFIG, "--seed", seed, "--difficulty", difficulty,
           "--observations", obs, "--truth", truth, *extra)
    return tag, obs, truth


EXTRA_ARGS = []  # extra arguments passed to our controller (e.g. --sample-port)


def controller_cmd(baseline, obs, cmd):
    if baseline:
        return [sys.executable, "-I", str(SAMPLE), str(obs), str(cmd), str(CONFIG)]
    return ["dotnet", str(DLL), str(obs), str(cmd), str(CONFIG), *EXTRA_ARGS]


def run_one(label, baseline, difficulty, seed, duration, check_determinism):
    tag, obs, truth = scenario(difficulty, seed, duration)
    out = RUNS / label / tag
    out.mkdir(parents=True, exist_ok=True)
    cmd, report = out / "commands.csv", out / "report.json"
    start = time.perf_counter()
    proc = subprocess.run(controller_cmd(baseline, obs, cmd), capture_output=True, text=True, timeout=20)
    runtime = time.perf_counter() - start
    if proc.returncode != 0:
        print(f"  {tag}: controller exit {proc.returncode}\n{proc.stderr[-2000:]}")
    py("evaluate", "--config", CONFIG, "--observations", obs, "--commands", cmd, "--truth", truth,
       "--report-json", report, "--report-txt", out / "report.txt")
    rep = json.loads(report.read_text(encoding="utf-8"))
    strict = strict_check.check(obs, cmd, CONFIG)
    deterministic = None
    if check_determinism:
        cmd2 = out / "commands_rerun.csv"
        subprocess.run(controller_cmd(baseline, obs, cmd2), capture_output=True, timeout=20)
        deterministic = filecmp.cmp(cmd, cmd2, shallow=False)
    return {"tag": tag, "difficulty": difficulty, "seed": seed, "exit": proc.returncode,
            "runtime": runtime, "report": rep, "strict": strict, "deterministic": deterministic}


def summarize(label, results, difficulties):
    lines = [f"# Bench results: {label}", "",
             f"Generated {time.strftime('%Y-%m-%d %H:%M')}, seeds: "
             f"{sorted({r['seed'] for r in results})}", ""]
    head = ("| difficulty | mean | worst | " + " | ".join(SHORT[c] for c in CATEGORIES)
            + " | shots | good | official safety viol. | strict viol. | val. errors | runtime s |")
    lines += [head, "|" + "---|" * (head.count("|") - 1)]
    all_rows = []
    for diff in difficulties + ["ALL"]:
        rows = results if diff == "ALL" else [r for r in results if r["difficulty"] == diff]
        if not rows:
            continue
        all_rows.append(diff)
        totals = [r["report"]["total_score"] for r in rows]
        cats = [statistics.mean(r["report"]["categories"][c]["score"] for r in rows) for c in CATEGORIES]
        mean = lambda key: statistics.mean(r["report"][key] for r in rows)  # noqa: E731
        lines.append(
            f"| {diff} | {statistics.mean(totals):.2f} | {min(totals):.2f} | "
            + " | ".join(f"{x:.2f}" for x in cats)
            + f" | {mean('shots_requested'):.1f} | {mean('successful_shots'):.1f}"
            + f" | {sum(r['report']['safety_violations'] for r in rows)}"
            + f" | {sum(r['strict']['total_violations'] for r in rows)}"
            + f" | {sum(len(r['report']['validation_errors']) for r in rows)}"
            + f" | {max(r['runtime'] for r in rows):.2f} |")
    # Strict-check breakdown.
    breakdown = {}
    for r in results:
        for k, val in r["strict"]["violations"].items():
            breakdown[k] = breakdown.get(k, 0) + val
    bad = {k: val for k, val in breakdown.items() if val}
    lines += ["", "Strict violations by type: " + (", ".join(f"{k}={val}" for k, val in bad.items()) or "none")]
    det = [r["deterministic"] for r in results if r["deterministic"] is not None]
    if det:
        lines.append(f"Deterministic reruns: {sum(det)}/{len(det)} identical")
    crashes = [r["tag"] for r in results if r["exit"] != 0]
    lines.append("Controller crashes: " + (", ".join(crashes) or "none"))
    lines += ["", "Per scenario totals: " + ", ".join(f"{r['tag']}={r['report']['total_score']:.2f}"
                                                     for r in results)]
    return "\n".join(lines) + "\n"


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--label", default="latest")
    ap.add_argument("--baseline", action="store_true", help="run the organizers' sample controller")
    ap.add_argument("--seeds", default="1-10", help="e.g. 1-10 or 1,2,5")
    ap.add_argument("--holdout", action="store_true", help="use holdout seeds 101-110")
    ap.add_argument("--difficulties", default="easy,medium,hard")
    ap.add_argument("--duration", type=float, default=None)
    ap.add_argument("--no-build", action="store_true")
    ap.add_argument("--no-save", action="store_true")
    ap.add_argument("--settings", help="controller_settings.json to pass to our controller")
    ap.add_argument("--sample-port", action="store_true", help="run our C# port of the sample controller")
    args = ap.parse_args()
    if args.settings:
        EXTRA_ARGS.append(str(Path(args.settings).resolve()))
    if args.sample_port:
        EXTRA_ARGS.append("--sample-port")

    seeds = parse_seeds("101-110" if args.holdout else args.seeds)
    difficulties = args.difficulties.split(",")
    if not args.baseline and not args.no_build:
        build = subprocess.run(["dotnet", "build", str(PROJECT), "-c", "Release", "--nologo", "-v", "q"],
                               capture_output=True, text=True)
        if build.returncode != 0:
            print(build.stdout[-4000:], build.stderr[-2000:])
            return 1

    results = []
    for diff in difficulties:
        for k, seed in enumerate(seeds):
            results.append(run_one(args.label, args.baseline, diff, seed, args.duration, check_determinism=(k == 0)))
    text = summarize(args.label + (" (holdout)" if args.holdout else ""), results, difficulties)
    print(text)
    if not args.no_save:
        RESULTS.mkdir(parents=True, exist_ok=True)
        name = args.label + ("_holdout" if args.holdout else "")
        (RESULTS / f"{name}.md").write_text(text, encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
