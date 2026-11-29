# Heat Controller — Autonomous Targeting and Control Policy

Our entry for the Heat Robotics **Autonomous Targeting and Control Policy Challenge**: an offline autonomous
controller written in C# (.NET 8). It reads a time-stamped stream of robot, launcher, computer-vision and
safety observations (`observations.csv`), processes the frames strictly in order, and writes one command row
per frame (`commands.csv`). Each row decides which target to engage, how to drive, where to aim the launcher,
what projectile speed to request, and when to fire. It follows the organizers' interface exactly:

```
controller observations.csv commands.csv interface_config.json
```

**Why:** real sensor data is messy. Detections are noisy, delayed or fake, targets disappear behind obstacles,
tracker IDs change, and safety signals can stop the robot at any moment. The organizers' sample controller
chases this noise and fires about 213 shots per 30-second scenario from a 20-round magazine. Our controller
tracks targets properly, makes few but accurate shots, and treats safety as the final word.

**Results on the organizers' practice benchmark:**
- **Tuning seeds:** mean **96.66 / 100** on 30 scenarios.
- **Holdout seeds:** **96.36** on 30 scenarios we never tuned on.
- **Baseline:** the sample controller scores 84.61.
- **Ceiling:** this is 99.6% of the best score possible under the same rules, even with perfect knowledge of the hidden answers.
- **Rules:** zero safety violations, every shot is a good shot, and no ammo, cooldown or acceleration violations.
- **Determinism:** the output is identical on every run.

---

## Challenge submission checklist

| # | Required item | Where it is |
|---|---|---|
| 1 | Controller source code | [`src/HeatController/`](src/HeatController/) |
| 2 | Clearly identified program entry point | [`src/HeatController/Program.cs`](src/HeatController/Program.cs) → `HeatController.Program.Main` ([details](#2-program-entry-point)) |
| 3 | Dependency information | [Dependencies and environment](#3-dependencies-and-environment) |
| 4 | Instructions for running the controller | [Running the controller](#4-running-the-controller) |
| 5 | Generated `commands.csv` for the validation scenario | [`commands.csv`](commands.csv) in the repository root, generated from the tester's default scenario ([section 5](#5-validation-scenario-commandscsv)) |
| 6 | Short description of the algorithm | [Algorithm](#6-algorithm) |
| 7 | Configuration files required by the controller | [Configuration files](#7-configuration-files) |
| 8 | Short presentation | [`presentation/`](presentation/). **Pending:** being prepared by the presentation team |

All other descriptions, setup and documentation are in this README, as the challenge allows.

---

## 1. Controller source code

| Path | Contents |
|---|---|
| `src/HeatController/Program.cs` | Entry point: argument handling, row loop, per-frame error isolation |
| `src/HeatController/Brain/` | The pipeline stages (`Controller.cs` orchestrates them); `Tracking/` holds the Kalman tracker |
| `src/HeatController/Config/` | `InterfaceConfig.cs` (reads `interface_config.json`) and `ControllerSettings.cs` (our tunables and their defaults) |
| `src/HeatController/Io/` | Streaming CSV reader (columns looked up by name) and writer |
| `src/HeatController/Model/` | Observation, detection and command types |
| `tests/HeatController.Tests/` | 16 xUnit unit tests |
| `tools/` | Python benchmark, rule checker, stress suite and analysis tools (not needed to run the controller) |

## 2. Program entry point

`src/HeatController/Program.cs`, method `HeatController.Program.Main(string[] args)`.

```
HeatController <observations.csv> <commands.csv> <interface_config.json> [controller_settings.json]
```

The program writes exactly one command row per observation row. It exits with code 0 once the output is
written, 2 for missing arguments, and 1 if the input file cannot be opened at all. If anything goes wrong
inside one frame, that frame gets a safe fallback row (stop, brake, no fire) and processing continues.

## 3. Dependencies and environment

- **To build and run from source:** the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
  (8.0 or later). There are no third-party runtime packages; only the .NET standard library is used.
- **To run without installing anything:** the self-contained executables (see section 4) include the .NET runtime.
- **Unit tests:** xUnit, Microsoft.NET.Test.Sdk and xunit.runner.visualstudio, restored automatically by
  `dotnet test`.
- **Benchmark tools (optional):** Python 3.9 or later, standard library only.
- **Tested on:** Windows 11, .NET SDK 8.0.428, Python 3.14.

## 4. Running the controller

### Build
```
dotnet build src/HeatController -c Release
```
This produces `src/HeatController/bin/Release/net8.0/HeatController.dll`.

### Run
```
dotnet src/HeatController/bin/Release/net8.0/HeatController.dll observations.csv commands.csv interface_config.json
```
`interface_config.json` is the organizers' file. A copy is in
`package/bench/autonomous_control_benchmark/autonomous_control_benchmark/interface_config.json`.

Use the built DLL rather than `dotnet run`, so that compile time doesn't count against the tester's
20-second timeout. A 600-frame scenario runs in about 0.25 s.

### Run through the organizers' tester
From `package/bench/autonomous_control_benchmark/autonomous_control_benchmark/`:
```
python benchmark.py generate --seed 42 --difficulty medium
python benchmark.py run -- dotnet <repo>/src/HeatController/bin/Release/net8.0/HeatController.dll {observations} {commands} {config}
python benchmark.py evaluate
```

### Self-contained executable (no .NET install needed)
```
dotnet publish src/HeatController -c Release -r win-x64   --self-contained true -p:PublishSingleFile=true -o publish/win-x64
dotnet publish src/HeatController -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o publish/linux-x64
```
Then run it directly:
```
publish/win-x64/HeatController.exe observations.csv commands.csv interface_config.json
```
On Linux, run `chmod +x publish/linux-x64/HeatController` first. The very first launch can take a few seconds
(antivirus scan and single-file extraction); later runs take about 0.25 s. The output is byte-identical to the DLL.

## 5. Validation scenario `commands.csv`

The organizers told us they generate scenarios with `benchmark.py` themselves. No separate validation file was
included in the package, so [`commands.csv`](commands.csv) is generated from the tester's **default scenario**:
`benchmark.py generate` with no options, which is seed 42, medium difficulty, 30 s (scenario ID
`practice_42_medium`). This is also the scenario in the organizers' quick-start guide.

| File | Contents |
|---|---|
| [`commands.csv`](commands.csv) | Our controller's output: 600 rows, one per frame |
| [`validation/observations.csv`](validation/observations.csv) | The input, exactly as `benchmark.py generate` produces it |
| [`validation/report.txt`](validation/report.txt) | The organizers' evaluator report for this run |

Result: **98.06 / 100**:
- 20 shots, all successful
- 0 safety violations and 0 validation errors
- 0 violations in our strict rule checker

The organizers' sample controller scores 82.05 on the same scenario, firing 182 shots.

To reproduce, from `package/bench/autonomous_control_benchmark/autonomous_control_benchmark/`:
```
python benchmark.py generate
python benchmark.py run -- dotnet <repo>/src/HeatController/bin/Release/net8.0/HeatController.dll {observations} {commands} {config}
python benchmark.py evaluate
```
The generator is deterministic, so this recreates the same `observations.csv` and the same `commands.csv`
byte for byte. If the organizers provide a different validation scenario, run the controller on it the same way:
```
dotnet src/HeatController/bin/Release/net8.0/HeatController.dll <validation_observations.csv> commands.csv <interface_config.json>
```

## 6. Algorithm

### Summary
A deterministic, single-pass state machine. For each observation row, in order, the controller runs one
pipeline and writes one command row. It never reads future rows. All state between frames (tracks, the current
target, shot count, previous command) lives in `Brain/Controller.cs` and its components.

```
observation row
   │
   ▼
1. Validate      ObservationValidator   clock, pose, safety flags, trustworthy detections
2. Track         TrackManager           Kalman filter per target, association by position
3. Select        TargetSelector         armor-priority choice, sticky across noise/occlusion
4. Aim           AimSolver              launcher yaw/pitch toward the filtered target
5. Drive         DriveController        approach to standoff, collision/boundary rules
6. Fire          FireController         one shot only when every condition holds
7. Safety gate   SafetyGate             e-stop / disabled / fault / permissions; can only make safer
8. Limit         Limits                 acceleration ramp (skipped for safety stops), final clamp
   │
   ▼
command row
```

**Design principles:**
- **Estimate before acting:** filter the noise before acting on it.
- **Stable identity:** keep following the same physical target even when its IDs change.
- **Shot quality over quantity:** only take shots that are fresh, accurate and aligned.
- **Safety last:** the safety gate is the final stage and can only make a command safer.

Every interface limit (velocities, accelerations, launcher range, projectile speed, cooldown, ammo, detection
age, aim tolerance, field size) is read from `interface_config.json` at runtime.

### 6.1 Validation
- **Defensive parsing:** columns are looked up by header name, and every cell is parsed with the invariant
  culture. Empty, non-numeric or non-finite cells become "missing", never zero.
- **Clock:** `timestamp_s` is used when it moves forward; otherwise the previous time plus `dt_s` (or the
  nominal 1/20 s).
- **Pose:** used when `localization_valid = 1`. Otherwise it is dead-reckoned from the last good pose using the
  body velocities and yaw rate, and the frame is marked *pose degraded*, which blocks firing.
- **Safety flags are read conservatively.** A missing permission counts as "not permitted", and a missing
  e-stop counts as active.
- **Detections are kept only if** they are valid, finite, no older than `max_detection_age_ms`, have
  confidence ≥ 0.58 and have visible fraction ≥ 0.5. This removes low-confidence, partly visible false
  detections.
- **Delayed detections** are moved forward by `velocity × age`.

### 6.2 Tracking
- **One constant-velocity Kalman filter per target.** X and Y are independent 2-state filters
  `[position, velocity]`. The detector's velocity estimate is fused as a second measurement, and height is
  low-pass filtered.
- **Association is by position, not by ID.** Every track is predicted to the current time. Detections are
  matched greedily by distance inside a gate that grows with speed, time unseen and filter uncertainty.
  A matching external `track_id` only halves the cost, as a tie-breaker. This keeps a target's identity when the
  tracker renumbers it.
- **Identity:** each track reports the latest external `track_id` it matched. It also keeps a vote count of
  armor IDs, so one misclassified frame (e.g. armor 99) does not change what the track is.
- **Lifecycle:** a track is confirmed after 2 hits within 5 frames. It coasts on its prediction for up to 2 s
  without measurements, then is deleted. Tracks that never confirm are dropped after 5 frames.

### 6.3 Target selection
- **Policy `ArmorPriority` (default):** pick the confirmed, visible track whose voted armor ID comes first in
  `[1, 2, 3, 4, 5]`. Ties are broken by a score of distance, filtered confidence, track age, speed and launcher
  reachability. The policy `Score` uses only that score.
- **Before anything is confirmed** (the first frames of a scenario), aim and drive at the best tentative
  track so the launcher starts moving immediately. Firing still requires a confirmed track.
- **Stickiness:** the current target is kept while it is unseen for up to 1.5 s, so a short occlusion keeps the
  aim on its predicted position. A challenger must be clearly better for 5 consecutive frames before we switch.

### 6.4 Aim and projectile speed
- **Yaw** is the bearing to the filtered target relative to the chassis. **Pitch** is
  `atan2(z, horizontal distance)`.
- **Optional flags, off by default** (`benchmark.py` scores straight line of sight, so they stay off):
  - `UseLead`: aim where the target will be after the projectile's flight time (iterated).
  - `CompensateRobotVelocity`: account for the robot's own motion in the lead calculation.
  - `UseGravity`: low-arc ballistic pitch.
- **Projectile speed** is always the interface maximum (30 m/s). The shortest flight time keeps lead and drop
  errors smallest under any projectile model.
- **Clamping and holding:** angles are clamped to the launcher range. With no target, the last aim is held
  instead of snapping back to zero.

### 6.5 Drive
- **Reference approach law:**
  - `vx = 0.45·(distance − 4 m)`, capped at ±1.5 m/s
  - `vy = 1.2·bearing`, capped at ±1 m/s
  - `ω = 1.1·bearing`, capped at ±1.4 rad/s
- **Collision warning:** no forward motion, and planar speed ≤ 0.8 m/s.
- **Boundary:** within 0.75 m of a field edge, any world-frame velocity toward that edge is removed. This applies
  only while the pose is inside the field, because the practice replay drives the robot far outside it.
- **Acceleration limits:** the change from the previous command is limited to the published linear and angular
  accelerations. A safety stop bypasses the ramp and goes to zero immediately.

### 6.6 Firing
A rising edge on `command_fire` (one shot) is requested only when all of these hold:
- **System:** enabled, ACTIVE, no e-stop, firing allowed, fire ready, launcher ready, no launcher fault, and
  health is not FAULT.
- **Pose:** not degraded.
- **Target:**
  - the selected track is confirmed and **detected in this frame**
  - its measurement is ≤ 100 ms old
  - it is in range and within launcher yaw reach
- **Accuracy:** the predicted aim uncertainty passes: `2·σ_angle + 0.01 ≤ valid_aim_error`, where `σ_angle` is
  the filter's position uncertainty divided by distance. The tolerance is tightened by 30% when health is
  DEGRADED.
- **Launcher:** the observed launcher yaw and pitch are within 0.04 rad of our command, so the launcher is
  physically pointing where we aim.
- **Cooldown:** `cooldown_s` plus one frame since our last shot, by our own clock, and the observed
  `cooldown_remaining_s` is 0.
- **Ammo:** our internal count, `min(observed ammo, initial_ammo − our shots)`, must be above 0. This works even
  if the observation columns never update.
- **Pacing:** time since the last shot ≥ `0.7 × time remaining / ammo left`, unless the shot quality is
  excellent. This spreads the magazine over the match.

The fire controller is told the *final* fire value after the safety gate, so its counters only include shots
that were actually commanded.

### 6.7 Safety gate (last stage)

| Condition | Motion | Brake | Fire | cancel_fire | State |
|---|---|---|---|---|---|
| emergency_stop | 0 | 1 | 0 | 1 | SAFE_STOP |
| disabled / mode ≠ ACTIVE | 0 | 1 | 0 | 1 | DISABLED |
| health FAULT | 0 | 1 | 0 | 1 | FAULT |
| movement not allowed | 0 | 1 | as allowed | – | – |
| firing not allowed / not ready / launcher fault | – | – | 0 | 1 | FAULT if launcher fault |

Tracking and aiming continue while the robot is disabled, so the controller is ready the moment it is
re-enabled. A final clamp guarantees every output is finite and within its published limit. A 20,000-case
randomized unit test covers NaN, ±∞ and extreme inputs.

### 6.8 Controller state label
`DISABLED`, `SAFE_STOP` and `FAULT` come from the safety gate. Otherwise the label is:
- `SEARCH`: no target
- `TRACK`: the target is coasting on its prediction
- `AIM`: the target is visible but we are not firing
- `COOLDOWN`: waiting on cooldown or pacing
- `FIRE`: a shot was requested this frame

### 6.9 Robustness
- **Per-frame isolation:** each frame runs inside its own error handler. A failure produces a safe fallback row,
  so the output always has one valid row per input row.
- **IDs and timestamps:** `frame_id` and `timestamp_s` are copied exactly as given. Missing or backward values
  are replaced by generated values that always move forward.
- **Determinism:** the output is identical across runs.
- **Stress suite:** `tools/stress.py` checks 15 corrupted-input cases, for example blank and garbage cells,
  missing columns, renumbered track IDs, lost localization and an all-disabled scenario. All 15 pass.

## 7. Configuration files

| File | Required? | Purpose |
|---|---|---|
| `interface_config.json` | **Yes** (3rd argument) | The organizers' limits and weights. Every limit is read from it at runtime; nothing is hard-coded. If it cannot be read, the published default values are used and a warning is printed. |
| `controller_settings.json` | No | Optional overrides for our tunables (defaults in `src/HeatController/Config/ControllerSettings.cs`). Put it next to the executable or DLL, or pass its path as a 4th argument. Any subset of keys is allowed. See [`controller_settings.example.json`](controller_settings.example.json). |

## 8. Presentation

**Status: pending.** The presentation team is preparing the slides; they will be added to
[`presentation/`](presentation/). The diagrams for the slides are ready in
[`presentation/diagrams/`](presentation/diagrams/), as 1920×1080 PNG and SVG:
- the pipeline, Kalman tracking, matching by position, track lifecycle, target selection, firing checks,
  safety gate and controller states
- two charts from real bench data

To regenerate them, run `python tools/make_diagrams.py`.

---

## Results and reproduction

| Scenarios (10 seeds each) | Sample controller | Ours, tuning (1-10) | Ours, holdout (101-110) |
|---|---|---|---|
| Easy | 94.22 | 97.93 | 97.63 |
| Medium | 82.07 | 96.42 | 96.14 |
| Hard | 77.55 | 95.63 | 95.30 |
| **All** | **84.61** | **96.66** | **96.36** |
| Honest ceiling (perfect knowledge, same rules) | – | 97.02 | 96.77 |
| Shots per scenario (ammo 20) | 213 | 19.3, 100% good | 20.0, 100% good |
| Strict-rule violations | 15,230 | 0 | 0 |

| Category (tuning) | Sample | Ours | Max |
|---|---|---|---|
| Target selection | 11.30 | 14.24 | 15 |
| Drivetrain control | 13.23 | 14.35 | 15 |
| Launcher tracking | 11.87 | 18.07 | 20 |
| Firing decisions | 28.20 | 30.00 | 30 |
| Safety compliance | 10.00 | 10.00 | 10 |
| Robustness | 10.00 | 10.00 | 10 |

The honest ceiling (`tools/ceiling.py`) is what a controller with perfect knowledge of the hidden truth would
score while obeying the same rules we do. It reports the target it actually aims at, stays within the launcher
range, stops when movement is forbidden, and respects the acceleration limits.

To reproduce:
```
dotnet test tests/HeatController.Tests                # 16 unit tests
python tools/bench.py --label baseline --baseline     # organizers' sample controller, seeds 1-10
python tools/bench.py --label m13                     # our controller, tuning seeds 1-10
python tools/bench.py --label m13 --holdout           # our controller, holdout seeds 101-110
python tools/stress.py                                # 15 corrupted-input cases
python tools/analyze_losses.py m13                    # where the remaining points are lost
python tools/ceiling.py 1-10                          # best score possible under our rules
```
`bench.py` does the following for every scenario:
- generates it with the organizers' `benchmark.py`
- runs the controller
- scores it with the official evaluator
- runs our stricter rule checker (`tools/strict_check.py`), which checks ammo, cooldown, acceleration and
  single-shot firing, rules the practice evaluator skips

It prints a table and saves it to `docs/results/<label>.md`. Every design decision, and the alternatives we
tested and rejected (including moving-average and alpha-beta filters in place of the Kalman filter), is
recorded with its evidence in [`docs/DECISIONS.md`](docs/DECISIONS.md).

## Assumptions
- **Evaluator:** the organizers told us they use `benchmark.py` themselves. Our design and tuning target it,
  with holdout seeds standing in for their hidden seeds.
- **Preferred target:** armor priority 1, 2, 3, 4, 5, which matches the practice data. Set `"Selection": "Score"`
  or change `ArmorPriority` in `controller_settings.json` if the rule is different.
- **Aim model:** straight line of sight to the target's current position, with no lead and no gravity, which is
  how `benchmark.py` scores aim. Set `UseLead` / `UseGravity` / `CompensateRobotVelocity` if the final evaluator scores a
  ballistic intercept.
- **Ammo and cooldown:** enforced internally regardless of whether `ammo_remaining` and `cooldown_remaining_s`
  update in the observations.
- **Acceleration limits:** always respected, except for safety stops, which go to zero immediately.

## Known limitations
- **Launcher range:** when the target is beyond the ±2.8 rad launcher yaw range, we clamp the aim. The drive law
  turns the chassis, but aim points are lost until it does: about 1.7 points per practice scenario, unavoidable
  without breaking the limit.
- **Hidden preferred target:** while the preferred target is occluded or not detected, we keep reporting it as
  the selected track and coast on its prediction. We do not claim a different visible target, so selection
  credit is lost for those frames.
- **Boundary rule:** applied only while the robot is inside the field (see 6.5).

## Repository layout
```
src/HeatController/          controller source (Program.cs = entry point)
tests/HeatController.Tests/  xUnit tests
tools/                       bench.py, strict_check.py, stress.py, analyze_losses.py, ceiling.py, handoff_data.py
docs/                        DECISIONS.md, results/ (saved bench tables), handoff/ (presentation material)
validation/                  input and evaluator report for the submitted commands.csv
commands.csv                 submitted output for the validation scenario
presentation/                presentation slides (pending)
package/                     organizers' files, unmodified
controller_settings.example.json
```

## Technologies
- **Controller:** C# on .NET 8; tested with xUnit.
- **Benchmark tools:** Python 3, standard library only.
- **Organizers' tools:** the benchmark (`benchmark.py`).
- **AI tools:** the code was written with Claude Code (Anthropic) as a programming assistant, under the team's
  direction and review.
