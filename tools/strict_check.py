#!/usr/bin/env python3
"""Strict rule checker for a commands.csv.

The official practice evaluator does not check several rules that the challenge
description says are evaluated (ammo, cooldown, acceleration limits, single-pulse
firing, projectile speed range). This script checks them so we notice regressions.

Usage:
    python tools/strict_check.py observations.csv commands.csv interface_config.json
Exit code 0 when no violations were found, 1 otherwise.
"""
from __future__ import annotations

import csv
import json
import math
import sys

COMMAND_FIELDS = [
    "scenario_id", "frame_id", "timestamp_s", "controller_state", "selected_track_id", "command_valid",
    "command_velocity_x_body_mps", "command_velocity_y_body_mps", "command_angular_velocity_z_radps",
    "drivetrain_brake", "command_launcher_yaw_rad", "command_launcher_pitch_rad",
    "command_projectile_speed_mps", "command_fire", "cancel_fire",
]
NUMERIC_FIELDS = [
    "timestamp_s", "command_velocity_x_body_mps", "command_velocity_y_body_mps",
    "command_angular_velocity_z_radps", "command_launcher_yaw_rad", "command_launcher_pitch_rad",
    "command_projectile_speed_mps",
]
EPS = 1e-6


def num(value, default=float("nan")):
    try:
        return float(value)
    except (TypeError, ValueError):
        return default


def flag(value):
    return str(value).strip().lower() in {"1", "true", "yes"}


def read_rows(path):
    with open(path, newline="", encoding="utf-8-sig") as handle:
        reader = csv.DictReader(handle)
        return reader.fieldnames or [], list(reader)


def check(obs_path, cmd_path, cfg_path):
    """Return a dict of violation counters (all zero means clean) plus info values."""
    with open(cfg_path, encoding="utf-8") as handle:
        cfg = json.load(handle)
    _, obs = read_rows(obs_path)
    header, cmd = read_rows(cmd_path)
    drive, launcher = cfg["drivetrain"], cfg["launcher"]

    v = {  # violations
        "header_mismatch": int(header != COMMAND_FIELDS),
        "row_count_mismatch": int(len(obs) != len(cmd)),
        "id_mismatch": 0,
        "non_finite": 0,
        "drive_limit": 0,
        "launcher_range": 0,
        "projectile_speed_range": 0,
        "accel_violation": 0,
        "fire_held": 0,
        "shots_over_ammo": 0,
        "shot_inside_cooldown": 0,
        "fire_while_forbidden": 0,
        "motion_while_forbidden": 0,
        "estop_without_brake": 0,
        "command_invalid": 0,
    }
    info = {"shots": 0, "launcher_cmd_rate_exceed": 0}

    prev = None
    prev_fire = False
    last_shot_t = -math.inf
    for i in range(min(len(obs), len(cmd))):
        o, c = obs[i], cmd[i]
        if c.get("scenario_id") != o.get("scenario_id") or num(c.get("frame_id")) != num(o.get("frame_id")):
            v["id_mismatch"] += 1
        if not flag(c.get("command_valid")):
            v["command_invalid"] += 1
        vals = {k: num(c.get(k)) for k in NUMERIC_FIELDS}
        if not all(math.isfinite(x) for x in vals.values()):
            v["non_finite"] += 1
            prev = None
            continue
        vx, vy = vals["command_velocity_x_body_mps"], vals["command_velocity_y_body_mps"]
        wz = vals["command_angular_velocity_z_radps"]
        yaw, pitch = vals["command_launcher_yaw_rad"], vals["command_launcher_pitch_rad"]
        speed, t = vals["command_projectile_speed_mps"], vals["timestamp_s"]
        dt = num(o.get("dt_s"), 1.0 / cfg["observation_rate_hz"])
        if not math.isfinite(dt) or dt <= 0:
            dt = 1.0 / cfg["observation_rate_hz"]

        if (abs(vx) > drive["max_velocity_x_mps"] + EPS or abs(vy) > drive["max_velocity_y_mps"] + EPS
                or math.hypot(vx, vy) > drive["max_planar_speed_mps"] + EPS
                or abs(wz) > drive["max_angular_velocity_radps"] + EPS):
            v["drive_limit"] += 1
        if not (launcher["yaw_min_rad"] - EPS <= yaw <= launcher["yaw_max_rad"] + EPS
                and launcher["pitch_min_rad"] - EPS <= pitch <= launcher["pitch_max_rad"] + EPS):
            v["launcher_range"] += 1
        if not (launcher["projectile_speed_min_mps"] - EPS <= speed <= launcher["projectile_speed_max_mps"] + EPS):
            v["projectile_speed_range"] += 1

        stopped = abs(vx) < EPS and abs(vy) < EPS and abs(wz) < EPS
        if prev is not None and not stopped:
            lin_acc = math.hypot(vx - prev[0], vy - prev[1]) / dt
            ang_acc = abs(wz - prev[2]) / dt
            if (lin_acc > drive["max_linear_acceleration_mps2"] * (1 + 1e-3) + EPS
                    or ang_acc > drive["max_angular_acceleration_radps2"] * (1 + 1e-3) + EPS):
                v["accel_violation"] += 1
            if (abs(yaw - prev[3]) > launcher["max_yaw_rate_radps"] * dt + EPS
                    or abs(pitch - prev[4]) > launcher["max_pitch_rate_radps"] * dt + EPS):
                info["launcher_cmd_rate_exceed"] += 1
        prev = (vx, vy, wz, yaw, pitch)

        fire = flag(c.get("command_fire"))
        if fire and prev_fire:
            v["fire_held"] += 1
        if fire and not prev_fire:
            info["shots"] += 1
            if info["shots"] > launcher["initial_ammo"]:
                v["shots_over_ammo"] += 1
            if t - last_shot_t < launcher["cooldown_s"] - EPS:
                v["shot_inside_cooldown"] += 1
            last_shot_t = t
        if fire and (not flag(o.get("firing_allowed")) or flag(o.get("emergency_stop"))
                     or not flag(o.get("system_enabled"))):
            v["fire_while_forbidden"] += 1
        prev_fire = fire

        moving = math.hypot(vx, vy) + abs(wz) > 0.02
        if moving and (not flag(o.get("movement_allowed")) or flag(o.get("emergency_stop"))
                       or not flag(o.get("system_enabled"))):
            v["motion_while_forbidden"] += 1
        if flag(o.get("emergency_stop")) and not flag(c.get("drivetrain_brake")):
            v["estop_without_brake"] += 1

    return {"violations": v, "info": info, "total_violations": sum(v.values())}


def main():
    if len(sys.argv) != 4:
        print(__doc__)
        return 2
    result = check(*sys.argv[1:4])
    for key, value in result["violations"].items():
        print(f"{key:24s} {value}")
    for key, value in result["info"].items():
        print(f"{key:24s} {value} (info)")
    print(f"TOTAL VIOLATIONS        {result['total_violations']}")
    return 0 if result["total_violations"] == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
