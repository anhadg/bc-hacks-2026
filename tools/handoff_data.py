#!/usr/bin/env python3
"""Export plot data for the presentation hand-off (docs/handoff/plot_data.json) and render
docs/handoff/handoff.html from docs/handoff/template.html.

Uses one practice scenario (default hard_1) already run by `bench.py --label baseline --baseline`
and `bench.py --label m13`. For each frame: ideal launcher yaw (hidden truth), the yaw commanded by
the sample controller and by ours, which track each one selected, and every shot with whether the
official evaluator counts it as good.
"""
import csv, json, math, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
def wrap(a): return (a + math.pi) % (2 * math.pi) - math.pi
def rows(p): return list(csv.DictReader(open(p, encoding="utf-8-sig")))

def main(scn="hard_1", ours="m13", base="baseline"):
    obs = rows(ROOT / f"runs/scenarios/{scn}/observations.csv")
    truth = rows(ROOT / f"runs/scenarios/{scn}/ground_truth.csv")
    out = {"scenario": scn, "t": [], "ideal_yaw": [], "preferred": [], "series": {}}
    for r, t in zip(obs, truth):
        out["t"].append(round(float(r["timestamp_s"]), 2))
        out["ideal_yaw"].append(round(float(t["ideal_yaw_rad"]), 4))
        out["preferred"].append(int(t["preferred_track_id"]))
    for name, label in (("sample", base), ("ours", ours)):
        cmd = rows(ROOT / f"runs/{label}/{scn}/commands.csv")
        yaw, sel, shots, last = [], [], [], False
        for r, c, t in zip(obs, cmd, truth):
            yaw.append(round(float(c["command_launcher_yaw_rad"]), 4))
            sel.append(int(float(c["selected_track_id"])))
            fire = c["command_fire"] == "1"
            if fire and not last:
                err = math.hypot(wrap(float(c["command_launcher_yaw_rad"]) - float(t["ideal_yaw_rad"])),
                                 float(c["command_launcher_pitch_rad"]) - float(t["ideal_pitch_rad"]))
                visible = {int(float(r[f"target_{j}_track_id"])): float(r[f"target_{j}_detection_age_ms"])
                           for j in range(4) if r[f"target_{j}_valid"] == "1"}
                s = sel[-1]
                legal = r["firing_allowed"] == "1" and r["fire_ready"] == "1" and s in visible and visible[s] <= 250
                shots.append({"t": round(float(r["timestamp_s"]), 2), "good": bool(legal and err <= 0.06),
                              "aim_err": round(err, 4)})
            last = fire
        out["series"][name] = {"yaw": yaw, "selected": sel, "shots": shots}
    path = ROOT / "docs/handoff/plot_data.json"
    path.write_text(json.dumps(out), encoding="utf-8")
    for n, s in out["series"].items():
        good = sum(x["good"] for x in s["shots"])
        right = sum(a == b for a, b in zip(s["selected"], out["preferred"]))
        print(f"{n}: {len(s['shots'])} shots, {good} good; selected preferred on {right}/{len(obs)} frames")
    print("wrote", path)
    template = ROOT / "docs/handoff/template.html"
    page = ROOT / "docs/handoff/handoff.html"
    page.write_text(template.read_text(encoding="utf-8").replace("__DATA__", json.dumps(out)), encoding="utf-8")
    print("wrote", page)

if __name__ == "__main__":
    main(*sys.argv[1:])
