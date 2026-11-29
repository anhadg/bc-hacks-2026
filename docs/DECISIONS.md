# Decisions

One line per decision, with bench evidence (tuning = seeds 1-10, holdout = seeds 101-110, all three difficulties; summaries in `docs/results/`).

| # | Decision | Evidence |
|---|---|---|
| 1 | C# port of the sample controller kept behind `--sample-port` to prove our CSV I/O. | Identical totals to the Python baseline on all 9 scenarios, seeds 1-3. |
| 2 | Full pipeline: filtered detections → per-track Kalman filter → sticky armor-priority selection → line-of-sight aim → reference drive law → gated firing → safety gate last. | Mean 84.61 → 96.22 (tuning), 95.87 (holdout). `baseline.md`, `m7.md`, `m7_holdout.md`. |
| 3 | Fire only high-quality shots with internal ammo (≤ 20) and cooldown accounting, paced over the match. | 19.3 shots/scenario, 100% good, firing 30.00/30; strict checker 0 violations (baseline: 15,230). |
| 4 | Boundary rule enforced only while the pose is inside the field (`BoundaryOnlyInsideField`). The practice replay puts the robot up to 9 m outside the field in every scenario and the reference drive ignores boundaries. | Drive 10.83 with the rule always on vs 14.25 inside-only vs 14.34 fully off (total 92.80 / 96.22 / 96.31). |
| 5 | Lead and gravity compensation off by default (`UseLead`, `UseGravity`): the practice reference aims at the target's current position with no drop. Pending organizer question 2. | Practice reference in `benchmark.py` uses `atan2(z, dist)` and the current target position. |
| 6 | Projectile speed command = interface maximum (30 m/s): minimises flight time, so lead and drop errors are smallest whichever model the final evaluator uses. | Not scored by the practice evaluator. |
