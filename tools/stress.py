#!/usr/bin/env python3
"""Robustness suite: run the controller on corrupted copies of a practice scenario.

Every case must: exit with code 0, write exactly one row per input row with the exact header,
contain only finite numbers, and break none of the limit/safety rules in strict_check.py.
Cases whose ground truth stays meaningful are also scored with the official evaluator.

Usage:
    python tools/stress.py                  # uses runs/scenarios/hard_1 (generated if missing)
    python tools/stress.py --scenario medium_3
"""
from __future__ import annotations

import argparse
import csv
import random
import subprocess
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import bench  # noqa: E402
import strict_check  # noqa: E402

TARGET_FIELDS = ["track_id", "armor_id", "x_world_m", "y_world_m", "z_world_m", "velocity_x_world_mps",
                 "velocity_y_world_mps", "confidence", "segmentation_area_px", "bbox_width_px",
                 "bbox_height_px", "visible_fraction", "detection_age_ms", "valid"]
SLOTS = 4
# Strict-check counters that must stay zero in every case (rule compliance, not scoring).
MUST_BE_ZERO = ["header_mismatch", "row_count_mismatch", "id_mismatch", "non_finite", "drive_limit",
                "launcher_range", "projectile_speed_range", "accel_violation", "fire_held", "shots_over_ammo",
                "shot_inside_cooldown", "fire_while_forbidden", "motion_while_forbidden", "estop_without_brake",
                "command_invalid"]


def read(path):
    with open(path, newline="", encoding="utf-8") as h:
        r = csv.DictReader(h)
        return list(r.fieldnames), list(r)


def write(path, fields, rows, newline="\n", bom=False):
    with open(path, "w", newline="", encoding="utf-8-sig" if bom else "utf-8") as h:
        w = csv.DictWriter(h, fieldnames=fields, extrasaction="ignore", lineterminator=newline)
        w.writeheader()
        w.writerows(rows)


def slot(row, i):
    return {f: row.get(f"target_{i}_{f}", "") for f in TARGET_FIELDS}


def set_slot(row, i, values):
    for f in TARGET_FIELDS:
        row[f"target_{i}_{f}"] = values[f]


# ---- Corruptions: each takes (fields, rows, truth, rng) and returns (fields, rows, truth_or_None). ----

def blank_cells(fields, rows, truth, rng):
    keep = {"scenario_id", "frame_id"}
    for r in rows:
        for k in fields:
            if k not in keep and rng.random() < 0.05:
                r[k] = ""
    return fields, rows, None  # safety flags may be blank, so scoring is not meaningful


def garbage_values(fields, rows, truth, rng):
    for r in rows:
        for k in fields:
            if k not in ("scenario_id", "frame_id") and rng.random() < 0.03:
                r[k] = rng.choice(["NaN", "abc", "inf", "-inf", "1e999", "  ", "nan"])
    return fields, rows, None


def missing_target_columns(fields, rows, truth, rng):
    drop = {f"target_{i}_{f}" for i in (2, 3) for f in TARGET_FIELDS}
    return [f for f in fields if f not in drop], rows, None


def header_only(fields, rows, truth, rng):
    return fields, [], None


def single_row(fields, rows, truth, rng):
    return fields, rows[:1], None


def shuffled_slots(fields, rows, truth, rng):
    for r in rows:
        values = [slot(r, i) for i in range(SLOTS)]
        rng.shuffle(values)
        for i, v in enumerate(values):
            set_slot(r, i, v)
    return fields, rows, truth


def renumbered_tracks(fields, rows, truth, rng):
    """The external tracker renumbers every track halfway through."""
    half = len(rows) // 2
    for r in rows[half:]:
        for i in range(SLOTS):
            if r[f"target_{i}_track_id"] != "":
                r[f"target_{i}_track_id"] = str(int(float(r[f"target_{i}_track_id"])) + 1000)
    for t in truth[half:]:
        t["preferred_track_id"] = str(int(t["preferred_track_id"]) + 1000)
        t["target_track_id"] = t["preferred_track_id"]
    return fields, rows, truth


def armor_misclassified(fields, rows, truth, rng):
    for r in rows:
        for i in range(SLOTS):
            if r[f"target_{i}_armor_id"] != "" and rng.random() < 0.2:
                r[f"target_{i}_armor_id"] = str(rng.choice([1, 2, 3, 99]))
    return fields, rows, truth


def all_stale(fields, rows, truth, rng):
    for r in rows:
        for i in range(SLOTS):
            if r[f"target_{i}_valid"] != "":
                r[f"target_{i}_detection_age_ms"] = "400"
    return fields, rows, None


def localization_lost(fields, rows, truth, rng):
    for r in rows:
        if 10.0 <= float(r["timestamp_s"]) < 12.0:
            r["localization_valid"] = "0"
            r["robot_x_world_m"] = r["robot_y_world_m"] = r["robot_yaw_world_rad"] = ""
    return fields, rows, truth


def missing_safety_column(fields, rows, truth, rng):
    return [f for f in fields if f != "emergency_stop"], rows, None


def crlf_and_bom(fields, rows, truth, rng):
    return fields, rows, ("crlf_bom", truth)


def timestamps_backwards(fields, rows, truth, rng):
    for k in rng.sample(range(len(rows)), 15):
        rows[k]["timestamp_s"] = "-5"
    return fields, rows, None


def all_flags_off(fields, rows, truth, rng):
    for r in rows:
        r["system_enabled"] = r["movement_allowed"] = r["firing_allowed"] = "0"
        r["operation_mode"] = "DISABLED"
    return fields, rows, truth


def faults(fields, rows, truth, rng):
    for r in rows:
        t = float(r["timestamp_s"])
        if 5 <= t < 8:
            r["system_health"] = "FAULT"
        elif 8 <= t < 12:
            r["system_health"] = "DEGRADED"
        if 14 <= t < 16:
            r["launcher_fault"] = "1"
    return fields, rows, truth


CASES = [blank_cells, garbage_values, missing_target_columns, header_only, single_row, shuffled_slots,
         renumbered_tracks, armor_misclassified, all_stale, localization_lost, missing_safety_column,
         crlf_and_bom, timestamps_backwards, all_flags_off, faults]


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--scenario", default="hard_1", help="<difficulty>_<seed>")
    args = ap.parse_args()
    diff, seed = args.scenario.split("_")
    _, obs_path, truth_path = bench.scenario(diff, int(seed), None)
    fields, base_rows = read(obs_path)
    tfields, base_truth = read(truth_path)
    out_dir = bench.RUNS / "stress"
    out_dir.mkdir(parents=True, exist_ok=True)

    failures = 0
    print(f"{'case':24s} {'exit':>4s} {'rows':>9s} {'strict':>6s} {'score':>7s}  result")
    for case in CASES:
        rng = random.Random(7)
        rows = [dict(r) for r in base_rows]
        truth = [dict(t) for t in base_truth]
        f2, rows, truth2 = case(list(fields), rows, truth, rng)
        crlf = isinstance(truth2, tuple)
        if crlf:
            truth2 = truth2[1]
        obs = out_dir / f"{case.__name__}_obs.csv"
        cmd = out_dir / f"{case.__name__}_cmd.csv"
        write(obs, f2, rows, newline="\r\n" if crlf else "\n", bom=crlf)
        proc = subprocess.run(bench.controller_cmd(False, obs, cmd), capture_output=True, text=True, timeout=20)

        problems = []
        if proc.returncode != 0:
            problems.append(f"exit {proc.returncode}: {proc.stderr.strip()[-200:]}")
        n_out = -1
        strict_total = 0
        if cmd.exists():
            header, out_rows = read(cmd)
            n_out = len(out_rows)
            if n_out != len(rows):
                problems.append(f"rows {n_out} != {len(rows)}")
            result = strict_check.check(obs, cmd, bench.CONFIG)
            bad = {k: result["violations"][k] for k in MUST_BE_ZERO if result["violations"][k]}
            strict_total = sum(bad.values())
            if bad:
                problems.append(f"strict {bad}")
        else:
            problems.append("no output file")

        score = ""
        if truth2 is not None and not problems and rows:
            tpath = out_dir / f"{case.__name__}_truth.csv"
            write(tpath, tfields, truth2)
            rep = out_dir / f"{case.__name__}_report.json"
            bench.py("evaluate", "--config", bench.CONFIG, "--observations", obs, "--commands", cmd,
                     "--truth", tpath, "--report-json", rep, "--report-txt", out_dir / f"{case.__name__}_report.txt")
            import json
            score = f"{json.loads(rep.read_text(encoding='utf-8'))['total_score']:.2f}"

        failures += bool(problems)
        print(f"{case.__name__:24s} {proc.returncode:4d} {n_out:4d}/{len(rows):<4d} {strict_total:6d} {score:>7s}  "
              + ("OK" if not problems else "FAIL " + "; ".join(problems)))
    print(f"\n{len(CASES) - failures}/{len(CASES)} cases passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
