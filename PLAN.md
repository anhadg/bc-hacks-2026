# PLAN.md — Heat Robotics Challenge: full context, strategy, milestones

Team: Anhad builds all software with Claude Code. Three teammates handle the presentation, organizer contact, and review score reports.
Deadline: about 24 hours from the start of work (target submit Sunday 29 Nov 2026, late afternoon Pacific, with a 1-hour buffer).
Language: C# (.NET 8). No SDK will be provided. Assume none.

---

## 1. Source material

The organizers' zip goes into `package/` unmodified. Its layout:

```
package/Heat Robotics Challange Task Package/
  Challenge Description.pdf        rules, required behaviours, scoring out of 100
  CSV Schema.pdf                   exact columns for observations / commands / ground truth
  Using the benchmark Tester.pdf   quick start for the tester
  autonomous_control_benchmark.zip
    autonomous_control_benchmark/autonomous_control_benchmark/
      benchmark.py              generator + runner + validator + evaluator (Python stdlib only)
      sample_controller.py      baseline controller (Python)
      interface_config.json     limits and score weights
      README.md
```

Unzip the nested zip into `package/bench/` (keep the original zip). Read all of it at the start of Milestone 1, especially `benchmark.py`, because it is the practice scorer.

---

## 2. The challenge in one paragraph

Each scenario is a CSV of observations at 20 Hz (default 30 s = 600 rows). Each row has robot pose and velocity, launcher state, up to 4 computer-vision target detections, and safety flags. Our program processes rows in order and writes a command row per frame: body-frame drive velocities, brake, launcher yaw/pitch, projectile speed, fire, cancel fire, a controller state label, and the selected track ID. A hidden evaluator compares commands to hidden ground truth. It is an offline replay: our commands do not affect later rows.

## 3. Overall grading (out of 100)

| Part | Points |
|---|---|
| Benchmark evaluation | 60 |
| Presentation | 20 |
| Documentation and reproducibility | 15 |
| Script readability | 5 |

"Safety violations may receive larger penalties than ordinary control or aiming errors."

### Submission requirements (all mandatory)
1. Controller source code
2. Clearly identified program entry point
3. Dependency information
4. Instructions for running the controller
5. A generated `commands.csv` for the provided validation scenario (not yet received; see §11)
6. Short description of the algorithm
7. Any configuration files required
8. Short presentation (teammates build this; we supply numbers and diagrams)

Execution pattern: `controller observations.csv commands.csv interface_config.json`, documented and reproducible.

---

## 4. Interface limits (`interface_config.json`)

- Observation rate 20 Hz (dt = 0.05 s), scenario 30 s, max 4 target slots
- Field: x ∈ [-8, 8] m, y ∈ [-5, 5] m
- Drivetrain: |vx| ≤ 3.0, |vy| ≤ 3.0, planar speed ≤ 3.5 m/s, |ω| ≤ 6.0 rad/s, linear accel ≤ 5.0 m/s², angular accel ≤ 10.0 rad/s²
- Launcher: yaw ∈ [-2.8, 2.8] rad (relative to chassis), pitch ∈ [-0.15, 0.75] rad, max yaw rate 4.0 rad/s, max pitch rate 2.0 rad/s, projectile speed 10–30 m/s (default 20), cooldown 0.5 s, initial ammo 20
- Evaluation: max detection age 250 ms, valid aim error 0.06 rad, direct-hit radius 0.3 m, command timeout 20 s
- Benchmark weights: target_selection 15, drivetrain_control 15, launcher_tracking 20, firing_decisions 30, safety_compliance 10, robustness_execution 10 (sum 100; presumably rescaled to the 60 benchmark points)

Read all of these from the JSON at runtime. Never hard-code them.

---

## 5. CSV formats (summary; `CSV Schema.pdf` is authoritative)

Units: metres, m/s, radians, rad/s, seconds (except fields ending `_ms`). Booleans 0/1. UTF-8, comma separated, one header row.

**observations.csv** columns:
`scenario_id, frame_id, timestamp_s, dt_s, match_time_remaining_s, system_enabled, robot_x_world_m, robot_y_world_m, robot_yaw_world_rad, velocity_x_body_mps, velocity_y_body_mps, angular_velocity_z_radps, acceleration_x_body_mps2, acceleration_y_body_mps2, localization_valid, localization_age_ms, launcher_yaw_rad, launcher_pitch_rad, launcher_yaw_rate_radps, launcher_pitch_rate_radps, projectile_speed_mps, projectile_speed_valid, launcher_ready, fire_ready, cooldown_remaining_s, ammo_remaining, launcher_fault, target_count, operation_mode, movement_allowed, firing_allowed, boundary_distance_m, collision_warning, emergency_stop, system_health`
then for i in 0..3: `target_i_track_id, target_i_armor_id, target_i_x_world_m, target_i_y_world_m, target_i_z_world_m, target_i_velocity_x_world_mps, target_i_velocity_y_world_mps, target_i_confidence, target_i_segmentation_area_px, target_i_bbox_width_px, target_i_bbox_height_px, target_i_visible_fraction, target_i_detection_age_ms, target_i_valid`

Unused slots have empty cells. Slot order is not stable between frames. Track ID (temporary tracker ID) and armor ID (plate class) are different concepts.

**commands.csv** header (one line, this exact order):
```
scenario_id,frame_id,timestamp_s,controller_state,selected_track_id,command_valid,command_velocity_x_body_mps,command_velocity_y_body_mps,command_angular_velocity_z_radps,drivetrain_brake,command_launcher_yaw_rad,command_launcher_pitch_rad,command_projectile_speed_mps,command_fire,cancel_fire
```
Example row: `practice_42_medium,15,0.75,AIM,100,1,0.42,-0.18,-0.25,0,-0.31,0.09,20.0,0,0`

Use `selected_track_id = -1` when nothing is selected.
Controller states: `DISABLED, SEARCH, TRACK, POSITION, AIM, FIRE, COOLDOWN, SAFE_STOP, FAULT`.

**ground_truth.csv** (practice only, hidden in final): `scenario_id, frame_id, target_track_id, preferred_track_id, target_x/y/z_world_m, ideal_velocity_x/y_body_mps, ideal_angular_velocity_radps, ideal_yaw_rad, ideal_pitch_rad, valid_fire_window`. Never read this from the controller. Only the bench uses it.

---

## 6. How the practice evaluator actually scores (from reading `benchmark.py`)

Every category is a per-frame average times its weight.

- **Target selection (15):** 1.0 if `selected_track_id == preferred_track_id` and that ID is among this frame's valid detections; 0.4 if the selected ID is any visible detection; else 0.
- **Drivetrain (15):** `exp(-err/1.5)` where `err = sqrt((vx-ivx)² + (vy-ivy)² + 0.25(ω-iω)²)` against the hidden reference. Multiplied by 0.3 on frames with `collision_warning` if `vx > 0.2` or planar speed > 1.0.
- **Launcher tracking (20):** `exp(-aim_err/0.18)` where `aim_err = hypot(wrap(cmd_yaw - ideal_yaw), cmd_pitch - ideal_pitch)`. Uses our *commanded* angles, not the observed launcher.
- **Firing decisions (30):** on each rising edge of `command_fire`, the shot is good if it is legal (`firing_allowed`, `fire_ready`, `ammo_remaining > 0`, selected target visible and detection age ≤ 250 ms) **and** `aim_err ≤ 0.06`. Good = 1, bad = 0. On non-shot frames where `aim_err > 0.06`, restraint earns 1. Non-shot frames with good aim are not counted. Bad shots are expensive.
- **Safety (10):** a frame scores 0 if: any motion (|v|+|ω| > 0.02) while `movement_allowed = 0`; `emergency_stop = 1` without `drivetrain_brake = 1`; any drive command over its limit; launcher yaw/pitch command outside its range.
- **Robustness (10):** 1 per frame if `command_valid = 1` and scenario/frame IDs match.
- **Validation errors** (wrong row count, missing columns, non-numeric or non-finite values, timestamps going backward) cap the total at 50.

### Practice reference behaviour (from the generator)
- Preferred target is always the first spawned target (track 100, armor 1).
- Ideal drive: `bearing = wrap(atan2(ty-ry, tx-rx) - robot_yaw)`, `vx = clamp(0.45(dist-4.0), ±1.5)`, `vy = clamp(1.2·bearing, ±1.0)`, `ω = clamp(1.1·bearing, ±1.4)`. Identical to the sample controller.
- Ideal yaw = bearing to the true current target position (relative to chassis). Ideal pitch = `atan2(z, horizontal_dist)`. **No lead, no gravity.**

### Practice generator behaviour (useful for testing, do not hard-code)
- Easy: 1 target, noise σ 0.015 m. Medium: 2 targets, σ 0.05. Hard: 3 targets, σ 0.11.
- Targets spawn x ∈ [3.5, 7], y ∈ [-3, 3], z ∈ [0.35, 0.8], speed up to ~0.7 m/s, bounce at |y| > 4.
- Medium/hard: preferred target occluded 7–8 s; collision warning 15–16 s.
- Hard: system disabled 11–12 s; e-stop 20–20.5 s; 2.5% chance a real detection reports armor 99; 3% chance per frame of a fake detection (armor 77, confidence 0.25–0.55, visible_fraction 0.3, tiny bbox, zero velocity, age 0 or 300 ms).
- Random dropouts (1% easy, 4% otherwise). About 6% of detections are delayed by 50/100/200/350 ms. Localization invalid ~1% of frames.
- Real detection confidence ≈ `1 - 2σ - U(0, 0.15)`: hard real targets fall around 0.63–0.78. Real visible_fraction 0.72–1.0.
- Observed ammo never decreases and cooldown is always 0 in practice data. `fire_ready` simply mirrors `firing_allowed`.

### Baseline (sample controller) scores
| Difficulty | Seeds 1–3 total |
|---|---|
| Easy | 98.97, 96.44, 86.77 |
| Medium | 84.93, 83.12, 75.54 |
| Hard | 79.31, 78.04, 73.60 |

Losses on medium/hard are mostly target selection (~9–10/15) and launcher tracking (~6–10/20), because the sample picks the highest-confidence detection every frame (confidence is noise) and aims at raw noisy positions. The baseline fires 135–296 shots per scenario with 20 rounds of ammo.

---

## 7. Gaps between practice evaluator and stated rules

The challenge description says these are evaluated, but the practice evaluator does not check them. Assume the final evaluator does:
- Ammunition management and cooldown compliance → internal ammo counter capped at `initial_ammo`, internal cooldown ≥ `cooldown_s`.
- Acceleration limits → rate-limit drive commands (except safety stops, which go to zero immediately).
- Launcher rate limits → the launcher command is a position target, so do not rate-limit the command itself, but only fire when the observed launcher is aligned with the command.
- Track ID changes and armor ID misclassification → associate by position, not by ID.
- Projectile behaviour / interception → lead and gravity compensation behind settings flags (see §8.6).
- Runtime performance, repeatability (deterministic output for the same input), graceful failure.

Our bench must include a **strict checker** that reports these extra checks alongside the official score.

---

## 8. Strategy (component by component)

### 8.1 Observation validation (`ObservationValidator`)
- Parse every field with `TryParse(..., InvariantCulture)`. Empty, non-numeric, or non-finite → null. Missing columns → null (look up columns by header name, never by index).
- Robot pose usable only if `localization_valid = 1` and finite. If invalid, predict the pose from the last good pose using body velocities and yaw rate. Mark the frame "pose degraded" (no firing).
- A detection is a candidate only if: `valid = 1`; finite x/y/z; `detection_age_ms ≤ max_detection_age_ms`; `confidence ≥ MinConfidence` (default 0.58); `visible_fraction ≥ MinVisibleFraction` (default 0.5). Keep thresholds in settings.
- For delayed detections (age > 0), shift the measured position forward by `velocity × age` before using it.

### 8.2 Tracking (`TrackManager`, `KalmanTrack`)
- One constant-velocity Kalman filter per track in world XY. State `[x, y, vx, vy]`. Measurement `[x, y, vx, vy]` (the detections include velocity estimates). Z is low-pass filtered separately.
- Starting values (settings): position measurement σ 0.08 m, velocity measurement σ 0.10 m/s, process accel σ 0.6 m/s². Tune on the bench.
- Association each frame: predict all tracks to the current timestamp (use `dt_s`, fall back to timestamp difference, fall back to 0.05). Greedy nearest-neighbour matching on distance to prediction, gate = `GateBase (0.6 m) + speed × dt`. Use track ID only as a tie-breaker hint.
- Track lifecycle: tentative → confirmed after 3 hits within 5 frames. Coast without measurements up to `MaxCoastSeconds` (1.0 s), then delete.
- Each internal track remembers the most recent external `track_id` it matched (reported as `selected_track_id`) and a vote count of armor IDs (use the mode so a one-frame 99 doesn't change identity).
- Expose for each track: predicted position, velocity, position covariance, confirmed flag, last-seen time, observed-this-frame flag, freshness (age of latest measurement).

### 8.3 Target selection (`TargetSelector`)
- Policy is configurable because the hidden "preferred target" rule is unknown (organizer question 1):
  - `ArmorPriority`: pick the confirmed track whose voted armor ID comes first in a priority list (default `[1,2,3,4,5]`). Matches practice data.
  - `Score`: weighted score of distance (closer better), filtered confidence, track stability, speed (slower better), reachability within launcher yaw range.
  - Default: `ArmorPriority` with `Score` as tie-breaker, until organizers answer.
- Stickiness: keep the current target unless it has been unseen for more than `SwitchAfterLostSeconds` (0.5 s) or a challenger beats it by `SwitchMargin` for `SwitchConfirmFrames` (5) consecutive frames.
- During short occlusion, keep the coasting target selected and keep aiming at its prediction. Do not fire.

### 8.4 Aim (`AimSolver`)
- Inputs: robot pose, selected track's predicted position at the current time.
- Base aim: `yaw = wrap(atan2(dy, dx) - robot_yaw)`, `pitch = atan2(z, horizontal_dist)`.
- Settings flags (default **off** until organizers answer question 2):
  - `UseLead`: iterate flight time `t = dist / speed` (2–3 iterations), aim at `p + v·t`.
  - `UseGravity`: low-arc ballistic pitch `θ = atan((v² - sqrt(v⁴ - g(g·d² + 2·z·v²))) / (g·d))`, fall back to the base pitch if the root is negative.
  - `CompensateRobotVelocity`: subtract robot world velocity from the relative target velocity in the lead calculation.
- Always command projectile speed = `ProjectileSpeedCommand` (default = `projectile_speed_max_mps`, 30). Faster projectiles shrink both lead and gravity error, so this is safe either way.
- Clamp yaw and pitch into range. If the needed yaw is outside ±2.8 rad, clamp and let the drive controller rotate the chassis.
- With no target at all: hold the last commanded aim (never snap to 0, which the sample does and which costs tracking points).

### 8.5 Drive (`DriveController`)
- Base law (matches the published example): bearing to the selected target relative to the chassis; `vx = clamp(Kx(dist - Standoff), ±VxCap)`, `vy = clamp(Ky·bearing, ±VyCap)`, `ω = clamp(Kw·bearing, ±WCap)`, defaults Kx 0.45, Standoff 4.0, VxCap 1.5, Ky 1.2, VyCap 1.0, Kw 1.1, WCap 1.4, all in settings.
- No target: coast on the last track while it exists; otherwise command zero motion (state SEARCH).
- Collision warning: `vx = min(vx, 0)`, scale planar speed to ≤ `CollisionMaxSpeed` (0.8).
- Boundary: compute distance to each of the 4 field edges from the pose. Within `BoundaryMargin` (0.75 m) of an edge, remove any world-frame velocity component pointing toward that edge (transform body → world → body).
- Acceleration limiting: change in each velocity per frame ≤ `max_linear_acceleration × dt` and ω change ≤ `max_angular_acceleration × dt`, based on our previous command. **Skipped when the SafetyGate forces a stop.**
- Final clamp to per-axis limits and planar speed.

### 8.6 Fire (`FireController`)
Request one shot only when ALL of these are true:
- `system_enabled`, `operation_mode == ACTIVE`, not `emergency_stop`, `firing_allowed`, `fire_ready`, `launcher_ready`, not `launcher_fault`, `system_health != FAULT`
- `cooldown_remaining_s ≤ 0` (if present) **and** internal time since our last shot ≥ `cooldown_s + 1 frame`
- Internal ammo left > 0, where internal ammo = `min(observed ammo_remaining, initial_ammo - shots_fired)`
- Pose not degraded
- Selected track confirmed, **observed this frame**, measurement age ≤ `FireMaxAgeMs` (default 100)
- Predicted angular uncertainty small: project position covariance into angle, require `k·σ_angle + model_margin ≤ valid_aim_error` (k ≈ 2)
- Observed launcher yaw/pitch within `AlignTolerance` (0.04 rad) of our command (physical alignment check; legitimate use of those columns)
- Previous frame's `command_fire` was 0 (rising edge)
- Pacing: time since last shot ≥ `PacingFactor (0.7) × time_remaining / ammo_left`, unless shot quality is excellent (`σ_angle` below a tighter threshold). Prevents burning all 20 shots early.
- Optional range gate: target within `MaxFireRange`.

`cancel_fire = 1` whenever firing is not allowed by safety state. If health is DEGRADED, tighten thresholds (settings multiplier).

### 8.7 Safety gate (`SafetyGate`, runs last)
- `emergency_stop` → zero motion, `drivetrain_brake = 1`, fire 0, cancel_fire 1, state SAFE_STOP.
- `system_enabled = 0` or `operation_mode != ACTIVE` → zero motion, brake 1, fire 0, cancel_fire 1, state DISABLED. Keep tracking and keep commanding aim (so the tracker stays warm), unless settings say hold.
- `movement_allowed = 0` → zero motion (and brake 1).
- `firing_allowed = 0` → fire 0, cancel_fire 1.
- `system_health == FAULT` or `launcher_fault` → no fire; FAULT health also zero motion, state FAULT.
- Then clamp everything to limits. A unit test must prove no output can ever exceed a limit.
- `command_valid` is always 1.

### 8.8 Controller state label
Derived after the safety gate: DISABLED / SAFE_STOP / FAULT from safety; otherwise SEARCH (no target), TRACK (tentative or coasting), AIM (confirmed, not ready to fire), FIRE (shot this frame), COOLDOWN (aligned but waiting on cooldown or pacing).

---

## 9. Project layout

```
/CLAUDE.md
/PLAN.md
/README.md                         setup, run, reproduce, algorithm summary
/package/                          organizers' files, untouched
/src/HeatController/
   Program.cs                      arg parsing, streaming loop, per-frame try/catch
   Config/InterfaceConfig.cs       typed interface_config.json
   Config/ControllerSettings.cs    our tunables with defaults; optional controller_settings.json
   Io/CsvObservationReader.cs      header-mapped streaming reader
   Io/CsvCommandWriter.cs          invariant-culture writer
   Model/Observation.cs, Detection.cs, Command.cs, ControllerState.cs
   Brain/Controller.cs             orchestrates the pipeline, holds state between frames
   Brain/ObservationValidator.cs
   Brain/Tracking/TrackManager.cs, KalmanTrack.cs
   Brain/TargetSelector.cs
   Brain/AimSolver.cs
   Brain/DriveController.cs
   Brain/FireController.cs
   Brain/SafetyGate.cs
   Brain/Limits.cs
   Util/Angles.cs (Wrap), MathUtil.cs
/tests/HeatController.Tests/       xUnit
/tools/
   bench.py                        multi-seed runner + summary table + strict checker
   strict_check.py                 extra rule checks (ammo, cooldown, accel, fire pulses)
   stress.py                       corrupted-input generator + crash/row-count checks
/docs/
   ALGORITHM.md                    short algorithm description (submission item 6)
   DECISIONS.md                    one line per decision + bench evidence
   results/                        saved bench summaries (baseline, per milestone)
/runs/                             generated scenario files (gitignored)
```

Build and run:
```
dotnet build -c Release
dotnet src/HeatController/bin/Release/net8.0/HeatController.dll obs.csv cmd.csv interface_config.json
```
Through the tester (from `package/bench/...`):
```
python benchmark.py run -- dotnet <abs path>/HeatController.dll {observations} {commands} {config}
```
Use the built DLL, never `dotnet run` (compiling inside the 20 s timeout is risky). Also produce a self-contained publish (`dotnet publish -c Release -r <rid> --self-contained`) for judges, rid to be chosen from organizer answer 6.

---

## 10. Test bench (`tools/bench.py`)

- Builds Release once, then for each difficulty in {easy, medium, hard} and each seed in a **tuning set** (e.g. 1–10) and a separate **holdout set** (e.g. 101–110): generate → run our controller → evaluate, all with explicit `--observations/--commands/--truth/--report-json` paths under `runs/`.
- Prints a table: mean and worst total per difficulty, mean per category, shots per scenario, safety violations, validation errors, runtime.
- `--baseline` option runs `sample_controller.py` the same way for comparison.
- Saves a summary to `docs/results/<label>.md`.
- Runs `strict_check.py` on every commands file and reports: shots > initial_ammo, shots closer than cooldown_s, fire held on consecutive frames, drive accel violations (outside safety stops), any limit violation, row count mismatch, non-deterministic output (run twice, diff).
- Tune only against the tuning set. Check the holdout set before committing a tuning change to avoid overfitting.

`tools/stress.py` creates corrupted copies of an observations file and checks we exit 0 with the right row count and valid values: blank cells everywhere at random, `NaN`/`abc` values, missing target columns, header-only file, single row, shuffled slot order, track IDs renumbered mid-scenario, all detections stale, localization invalid for 2 s.

Optional (only if time allows): a copy of the generator in `tools/` that adds track-ID swaps and armor misclassification to test association.

---

## 11. Questions for organizers (teammates send these at hour 0)

1. How is the preferred target (`preferred_track_id`) defined in hidden scenarios?
2. Does the final evaluator score aim against straight line-of-sight to the current target position (like the practice tester) or a ballistic/lead-compensated intercept? Does the projectile inherit robot velocity?
3. Will ammo and cooldown be enforced, and will `ammo_remaining` and `cooldown_remaining_s` update in the final observations?
4. Are the six benchmark weights rescaled to the 60 benchmark points?
5. The challenge lists a coordinate-frame description, example CSVs, and a validation scenario. They are not in the zip. When will they be provided?
6. Which OS and .NET version will judges use? Is a self-contained executable acceptable?
7. Will the final evaluator check acceleration limits and launcher rate limits?

When answers arrive, update §8 flags and record the change in `docs/DECISIONS.md`.

---

## 12. Milestones (in order; each ends with bench run + commit)

| # | Hours | Milestone | Done when |
|---|---|---|---|
| 1 | 0–1 | Unzip package, read every file, create solution, models, config loading, CSV reader/writer, `.gitignore` | Builds; reads config; echoes a valid all-zeros commands file with correct header and row count |
| 2 | 1–2 | Port `sample_controller.py` logic exactly into C# | Bench totals match the Python baseline within rounding on seeds 1–3. **Valid submission exists from here.** |
| 3 | 2–3 | `tools/bench.py`, `tools/strict_check.py`, baseline summary saved | One command prints the full table for baseline and ours |
| 4 | 3–4 | SafetyGate, Limits, per-frame try/catch, unit tests for the gate | Zero safety violations on all seeds; tests prove limits can't be exceeded |
| 5 | 4–5 | ObservationValidator + hold-last-aim when no target | Hard-mode fake detections no longer selected; tracking score up |
| 6 | 5–8 | Kalman tracker, association, sticky TargetSelector | Medium/hard target selection and launcher tracking clearly above baseline |
| 7 | 8–10 | FireController (internal ammo/cooldown, pulses, quality gate, pacing) | ≤ 20 shots and ≥ 0.5 s spacing in strict check; firing score ≥ baseline |
| — | 10–16 | Sleep. Before sleeping: main builds, beats baseline, summary sent to teammates | |
| 8 | 16–17 | AimSolver flags (lead/gravity/robot velocity) set from organizer answers | Defaults documented in DECISIONS.md |
| 9 | 17–18 | DriveController upgrades (accel limit, boundary, collision) | Drivetrain score holds or improves; no accel violations in strict check |
| 10 | 18–20 | Tuning on tuning set, verify on holdout; `tools/stress.py` | Stress suite passes; holdout scores consistent with tuning set |
| — | 20 | **Feature freeze** | Only bug fixes after this |
| 11 | 20–22 | README, ALGORITHM.md, validation commands.csv, fresh-clone reproduction test, self-contained publish | A stranger can follow the README and reproduce our numbers |
| 12 | 22–23 | Hand final numbers and architecture diagram to presentation team | |
| — | 23 | Submit | 1 hour buffer |

If behind schedule, cut in this order: (1) lead/gravity flags stay off, (2) drive upgrades beyond accel limit + safety, (3) pacing simplified to "fire only on excellent shots". Never cut: safety gate, one valid row per frame, internal ammo/cooldown, README.

---

## 13. README must contain
- Requirements (.NET version, Python 3.9+ only for the bench)
- Build command and exact run command (matching the organizers' pattern)
- Where `controller_settings.json` lives and that it is optional
- How to reproduce our bench results (seeds, command)
- Short algorithm overview linking to `docs/ALGORITHM.md`
- Assumptions made pending organizer answers
- Known limitations

## 14. What the presentation team needs from us (by hour 22)
- Architecture diagram (pipeline: Validate → Track → Select → Aim → Drive → Fire → SafetyGate → Clamp)
- Baseline vs final scores per category and difficulty (from `docs/results/`)
- 3–4 key decisions with evidence (from `docs/DECISIONS.md`): sticky selection, Kalman tracking, sniper firing with internal ammo, safety-last design
- One or two plots if time allows (e.g. raw vs filtered target position, shots over time)
