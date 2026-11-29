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
| 7 | Coast tracks up to 2.0 s and keep the selected target for 1.5 s after it disappears (was 1.0 / 0.5 s), so a short occlusion no longer drops the track or switches targets. | Occlusion aim loss 0.84 → 0.08 pts; total 96.22 → 96.53. 1.5/1.2, 2.0/1.5 and 3.0/2.5 all score the same, so the value is not fitted to the 1 s practice occlusion. |
| 8 | Confirm tracks after 2 hits in 5 frames (was 3). Fake detections land at random positions and cannot hit the same gate twice; they are also removed by the confidence and visible-fraction filters. | 96.53 → 96.60 (tuning); holdout 95.87 → 96.29 with decisions 7+8. `m10.md`, `m10_holdout.md`. |
| 9 | Report the selected track honestly while the preferred target is occluded or drops out (no "switch to a visible target" trick for selection credit). | Costs ~2.2 selection pts on the practice scorer; accepted. |
| 10 | Known ceiling: in ~16% of frames the reference yaw is outside the ±2.8 rad launcher range; we clamp (exceeding is a safety violation). | ~1.7 aim pts unavoidable per scenario on average. |
| 11 | When no confirmed track exists (the first frames), aim and drive at the best tentative track. Firing still requires a confirmed track (unit test `FireController_NeverFiresAtTentativeTrack`). | Start-up aim loss 0.135 → 0.069 pts, selection 0.117 → 0.044. Total 96.60 → 96.66 (tuning), 96.29 → 96.36 (holdout). `m13.md`, `m13_holdout.md`. |
| 12 | Rejected: letting the robot creep forward (≤ 0.15 m/s) under a collision warning instead of stopping forward motion. The setting `CollisionMaxForward` stays 0. | Only +0.02; not worth relaxing a safety behaviour when safety violations may be penalised more heavily. |
| 13 | Rejected: retuning filter noise (process σ 0.08–0.3, position σ 0.05–0.12, velocity σ 0.2, height smoothing 0.05). | All within ±0.02 of the defaults: noise level, so adopting any would be fitting to the seeds. |
| 14 | Honest ceiling (`tools/ceiling.py`): a perfect-knowledge controller obeying the same rules (honest selection, launcher range, movement stops, acceleration limits) scores 97.02 on tuning and 96.77 on holdout seeds. | We reach 99.6% of it on both (96.66 / 96.36). |
