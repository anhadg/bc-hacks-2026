# Algorithm

The controller is a deterministic, single-pass state machine. For each observation row, in order, it runs one
pipeline and writes one command row. It never reads future rows. All state is carried between frames inside
`Brain/Controller.cs` and its components.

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

Every interface limit (velocities, accelerations, launcher range, projectile speed, cooldown, ammo,
detection age, aim tolerance, field size) is read from `interface_config.json` at runtime. Our own tunables
are in `Config/ControllerSettings.cs` and can be overridden by an optional `controller_settings.json`.

## 1. Validation
- Columns are looked up by header name. Every cell is parsed with the invariant culture. Empty, non-numeric
  or non-finite cells become "missing", never zero.
- **Clock:** `timestamp_s` is used when it moves forward; otherwise the previous time plus `dt_s` (or the
  nominal 1/20 s).
- **Pose:** used when `localization_valid = 1`. Otherwise it is dead-reckoned from the last good pose using
  the body velocities and yaw rate, and the frame is marked *pose degraded* (no firing).
- **Safety flags are read conservatively.** A missing permission counts as "not permitted", and a missing
  e-stop counts as active.
- **Detections** are kept only if they are valid, finite, no older than `max_detection_age_ms`, have
  confidence ≥ 0.58 and have visible fraction ≥ 0.5. This removes the low-confidence, partly visible false
  detections. Delayed detections are moved forward by `velocity × age`.

## 2. Tracking
- One constant-velocity Kalman filter per target. X and Y are independent 2-state filters
  `[position, velocity]`. The detector's velocity estimate is fused as a second measurement. Height is low-pass
  filtered.
- **Association is by position, not by ID.** Every track is predicted to the current time. Detections are
  matched greedily by distance inside a gate that grows with speed, time unseen, and filter uncertainty.
  A matching external `track_id` only halves the cost, as a tie-breaker. This keeps a target's identity
  when the tracker renumbers it, and the stress suite checks this.
- Each track remembers the latest external `track_id` it matched; that is what we report. It also keeps a
  vote count of armor IDs, so one misclassified frame (e.g. armor 99) does not change what the track is.
- **Lifecycle:** a track is confirmed after 2 hits within 5 frames. It coasts on its prediction for up to
  2 s without measurements, then is deleted. Tracks that never confirm are dropped after 5 frames.

## 3. Target selection
- **Policy `ArmorPriority` (default):** the confirmed, visible track whose voted armor ID comes first in
  `[1, 2, 3, 4, 5]`. Ties are broken by a score of distance, filtered confidence, track age, speed and launcher
  reachability. The policy `Score` uses only that score.
- **Before anything is confirmed** (the first frames of a scenario), aim and drive at the best tentative
  track so the launcher starts moving immediately. Firing still requires a confirmed track.
- **Stickiness:** the current target is kept while it is unseen for up to 1.5 s, so a short occlusion keeps
  the aim on its predicted position. A challenger must be clearly better for 5 consecutive frames before we
  switch.

## 4. Aim
- **Yaw** is the bearing to the filtered target relative to the chassis. **Pitch** is `atan2(z, horizontal distance)`.
  This matches the practice reference.
- **Optional flags, off by default** (pending organizer guidance): `UseLead` (aim where the target will be after the
  projectile's flight time, iterated), `CompensateRobotVelocity`, and `UseGravity` (low-arc ballistic pitch).
- **Projectile speed** is always the interface maximum (30 m/s). The shortest flight time keeps lead and drop
  errors smallest under any projectile model.
- **Clamping and holding:** angles are clamped to the launcher range. With no target, the last aim is held
  instead of snapping to zero.

## 5. Drive
- **Reference law** (the same as the published example): `vx = 0.45·(distance − 4 m)` capped at ±1.5,
  `vy = 1.2·bearing` capped at ±1, `ω = 1.1·bearing` capped at ±1.4.
- **Collision warning:** no forward motion, and planar speed ≤ 0.8 m/s.
- **Boundary:** within 0.75 m of a field edge, any world-frame velocity toward that edge is removed. This is
  applied only while the pose is inside the field. The practice replay drives the robot far outside the field,
  and blocking motion there is meaningless.
- **Acceleration limits:** the change from the previous command is limited to the published linear and angular
  accelerations. A safety stop bypasses the ramp and goes to zero immediately.

## 6. Firing
A rising edge on `command_fire` (one shot) is requested only when all of these hold:
- **System:** enabled, ACTIVE, no e-stop, firing allowed, fire ready, launcher ready, no launcher fault, health not FAULT.
- **Pose:** not degraded.
- **Target:** the selected track is confirmed, **detected in this frame**, its measurement is ≤ 100 ms old,
  and it is in range and within launcher yaw reach.
- **Accuracy:** the predicted aim uncertainty passes: `2·σ_angle + 0.01 ≤ valid_aim_error`, where `σ_angle`
  is the filter's position uncertainty divided by distance. The tolerance is tightened by 30% when health is
  DEGRADED.
- **Launcher:** the observed launcher yaw and pitch are within 0.04 rad of our command, so it is physically
  pointing where we aim.
- **Cooldown:** `cooldown_s` plus one frame since our last shot, by our own clock, and the observed
  `cooldown_remaining_s` is 0.
- **Ammo:** internal count = `min(observed ammo, initial_ammo − our shots)` > 0. This works even when the
  observation columns do not update.
- **Pacing:** time since the last shot ≥ `0.7 × time remaining / ammo left`, unless the shot quality is
  excellent. This spreads the magazine over the match.

The fire controller is told the *final* fire value after the safety gate, so its counters only count shots that
were actually commanded.

## 7. Safety gate (last stage)
| Condition | Motion | Brake | Fire | cancel_fire | State |
|---|---|---|---|---|---|
| emergency_stop | 0 | 1 | 0 | 1 | SAFE_STOP |
| disabled / mode ≠ ACTIVE | 0 | 1 | 0 | 1 | DISABLED |
| health FAULT | 0 | 1 | 0 | 1 | FAULT |
| movement not allowed | 0 | 1 | as allowed | – | – |
| firing not allowed / not ready / launcher fault | – | – | 0 | 1 | FAULT if launcher fault |

Tracking and aiming continue while disabled, so the controller is ready the moment it is re-enabled. A final
clamp guarantees every output is finite and within its published limit. A 20,000-case randomized unit test
covers NaN, ±∞ and extreme inputs.

## 8. Controller state label
`DISABLED`, `SAFE_STOP` and `FAULT` come from the safety gate. Otherwise the label is:
- `SEARCH`: no target
- `TRACK`: target coasting on its prediction
- `AIM`: target visible, not firing
- `COOLDOWN`: waiting on cooldown or pacing
- `FIRE`: shot this frame

## 9. Robustness
- **Per-frame isolation:** each frame runs inside its own try/catch. A failure produces a safe fallback row
  (stop, brake, no fire), so the output always has one valid row per input row.
- **Repeated IDs and times:** `frame_id` and `timestamp_s` are echoed exactly as given. Missing or backward
  values are replaced by synthesized monotonic ones.
- **Determinism:** output is identical across runs (checked by the bench), and a 600-frame scenario runs in
  about 0.2 s.
