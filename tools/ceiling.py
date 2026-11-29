#!/usr/bin/env python3
"""Estimate the practice benchmark's honest ceiling: a controller with perfect knowledge of the
hidden truth that still obeys the same rules we do. It reports the preferred track (credit only when
that track is detected), aims at the true target clamped to the launcher range, drives exactly the
reference except where movement is forbidden (zero) and ramps at the acceleration limit, and fires
only good shots. Firing, safety and robustness are taken as full marks.

Usage: python tools/ceiling.py [seeds, default 1-10]
"""
import csv, json, math, sys
from pathlib import Path
ROOT = Path(__file__).resolve().parent.parent
cfg = json.load(open(ROOT / "package/bench/autonomous_control_benchmark/autonomous_control_benchmark/interface_config.json"))

def wrap(a): return (a + math.pi) % (2 * math.pi) - math.pi

def ceiling(diff, seed):
    d = ROOT / f"runs/scenarios/{diff}_{seed}"
    obs = list(csv.DictReader(open(d / "observations.csv")))
    truth = list(csv.DictReader(open(d / "ground_truth.csv")))
    lim, dt = cfg["launcher"], 1 / cfg["observation_rate_hz"]
    amax, wmax = cfg["drivetrain"]["max_linear_acceleration_mps2"] * dt, cfg["drivetrain"]["max_angular_acceleration_radps2"] * dt
    sel = drv = aim = 0.0
    pv = (0.0, 0.0, 0.0)
    for o, t in zip(obs, truth):
        ids = [int(float(o[f"target_{j}_track_id"])) for j in range(4) if o[f"target_{j}_valid"] == "1"]
        sel += int(t["preferred_track_id"]) in ids
        iyaw = float(t["ideal_yaw_rad"])
        aim += math.exp(-abs(iyaw - max(lim["yaw_min_rad"], min(lim["yaw_max_rad"], iyaw))) / 0.18)
        ivx, ivy, iw = (float(t[k]) for k in ("ideal_velocity_x_body_mps", "ideal_velocity_y_body_mps", "ideal_angular_velocity_radps"))
        if o["movement_allowed"] != "1":
            vx = vy = w = 0.0
        else:
            dvx, dvy = ivx - pv[0], ivy - pv[1]
            dv = math.hypot(dvx, dvy)
            k = min(1.0, amax / dv) if dv > 0 else 1.0
            vx, vy = pv[0] + dvx * k, pv[1] + dvy * k
            w = pv[2] + max(-wmax, min(wmax, iw - pv[2]))
        err = math.sqrt((vx - ivx) ** 2 + (vy - ivy) ** 2 + 0.25 * (w - iw) ** 2)
        s = math.exp(-err / 1.5)
        if o["collision_warning"] == "1" and (vx > 0.2 or math.hypot(vx, vy) > 1.0):
            s *= 0.3  # a collision-safe controller would also slow down; treat like ours conservatively
        drv += s
        pv = (vx, vy, w)
    n = len(obs)
    wts = cfg["evaluation"]["weights"]
    return (wts["target_selection"] * sel / n + wts["drivetrain_control"] * drv / n + wts["launcher_tracking"] * aim / n
            + wts["firing_decisions"] + wts["safety_compliance"] + wts["robustness_execution"])

if __name__ == "__main__":
    lo, hi = map(int, (sys.argv[1] if len(sys.argv) > 1 else "1-10").split("-"))
    allv = []
    for diff in ("easy", "medium", "hard"):
        v = [ceiling(diff, s) for s in range(lo, hi + 1)]
        allv += v
        print(f"{diff:7s} ceiling mean {sum(v) / len(v):.2f}")
    print(f"ALL     ceiling mean {sum(allv) / len(allv):.2f}")
