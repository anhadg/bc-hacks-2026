# Heat Robotics Challenge — Autonomous Targeting Controller

An offline autonomous targeting and control controller written in C# (.NET 8). It reads `observations.csv`,
processes the frames in order, and writes `commands.csv`, one row per frame. The organizers' interface
contract is followed exactly:

```
controller observations.csv commands.csv interface_config.json
```

**Practice benchmark:** mean **96.66 / 100** on 30 tuning scenarios and **96.36** on 30 holdout scenarios
(seeds never used for tuning). That is 99.6% of the practice scorer's honest ceiling (see below). The organizers' sample controller scores 84.61. There are zero safety
violations, every shot is a good shot, there are no ammo, cooldown or acceleration violations, and output is
deterministic. The full algorithm is described in [docs/ALGORITHM.md](docs/ALGORITHM.md).

## Requirements
- **Controller:** the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) to build, or nothing
  extra when using a self-contained executable (see below). There are no third-party packages.
- **Benchmark tools only:** Python 3.9+ (standard library only).
- **Tested on:** Windows 11, .NET SDK 8.0.428, Python 3.14.

## Program entry point
`src/HeatController/Program.cs` → `HeatController.Program.Main`. The control pipeline is in
`src/HeatController/Brain/Controller.cs`.

## Build
```
dotnet build src/HeatController -c Release
```
This produces `src/HeatController/bin/Release/net8.0/HeatController.dll`.

## Run
```
dotnet src/HeatController/bin/Release/net8.0/HeatController.dll observations.csv commands.csv interface_config.json
```
`interface_config.json` is the organizers' file, at
`package/bench/autonomous_control_benchmark/autonomous_control_benchmark/interface_config.json`.

Through the organizers' tester, run from that folder:
```
python benchmark.py generate --seed 42 --difficulty medium
python benchmark.py run -- dotnet <repo>/src/HeatController/bin/Release/net8.0/HeatController.dll {observations} {commands} {config}
python benchmark.py evaluate
```
Use the built DLL rather than `dotnet run`, so that compile time doesn't count against the 20 s timeout.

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
(antivirus scan and single-file extraction); later runs take about 0.25 s. Output is byte-identical to the DLL.

### Optional settings
Our tunables have defaults in `src/HeatController/Config/ControllerSettings.cs`, so **no settings file is
required**. To override any subset of them, do one of:
- put a `controller_settings.json` next to the executable or DLL, or
- pass the file's path as a 4th argument:
  `HeatController observations.csv commands.csv interface_config.json my_settings.json`

See [controller_settings.example.json](controller_settings.example.json). Interface limits are never set
here: they always come from `interface_config.json`.

## Reproduce our results
```
dotnet test tests/HeatController.Tests                # 16 unit tests
python tools/bench.py --label baseline --baseline     # organizers' sample controller, seeds 1-10
python tools/bench.py --label m13                     # our controller, tuning seeds 1-10
python tools/bench.py --label m13 --holdout           # our controller, holdout seeds 101-110
python tools/stress.py                                # 15 corrupted-input cases
python tools/analyze_losses.py m13                    # where the remaining points are lost
python tools/ceiling.py 1-10                           # best score possible under our rules
```
`bench.py` generates every scenario with the organizers' `benchmark.py`, runs the controller, scores it with
the official evaluator, and runs our stricter rule checker (`tools/strict_check.py`). It prints a table and
saves it to `docs/results/<label>.md`. Generated files go to `runs/`.

| Scenarios (10 seeds each) | Sample controller | Ours, tuning (1-10) | Ours, holdout (101-110) |
|---|---|---|---|
| Easy | 94.22 | 97.93 | 97.63 |
| Medium | 82.07 | 96.42 | 96.14 |
| Hard | 77.55 | 95.63 | 95.30 |
| **All** | **84.61** | **96.66** | **96.36** |
| Honest ceiling (perfect knowledge, same rules) | – | 97.02 | 96.77 |
| Shots per scenario (ammo 20) | 213 | 19.3, 100% good | 20.0, 100% good |
| Strict-rule violations | 15,230 | 0 | 0 |

The per-category breakdown is in [docs/results/](docs/results/). Design decisions and the bench evidence for
each are in [docs/DECISIONS.md](docs/DECISIONS.md).

The honest ceiling (`tools/ceiling.py`) is what a controller with perfect knowledge of the hidden truth
would score while obeying the same rules we do: it reports the target it actually aims at, stays within
the launcher range, stops when movement is forbidden, and respects the acceleration limits.

## Algorithm overview
Validate → Track → Select → Aim → Drive → Fire → Safety gate → Clamp, once per frame:
1. **Validate:** parse defensively, dead-reckon the pose when localization is invalid, read safety flags
   conservatively, and drop stale, low-confidence or partly visible detections.
2. **Track:** a constant-velocity Kalman filter per target, associated by position (not by track ID), with
   armor-ID voting. It survives renumbered IDs, misclassified armor and short occlusions.
3. **Select:** an armor-priority policy with stickiness. The choice is kept through occlusions and only
   switched after a sustained, clear advantage.
4. **Aim:** line of sight to the filtered target. Lead and gravity compensation are available behind flags.
5. **Drive:** the reference approach law, plus collision and boundary rules and acceleration limits.
6. **Fire:** single pulses only, when the target is fresh, the estimate is accurate and the launcher is
   aligned. Internal ammo and cooldown accounting, and pacing over the match.
7. **Safety gate:** runs last and can only make a command safer. A final clamp to all published limits.

Details: [docs/ALGORITHM.md](docs/ALGORITHM.md).

## Repository layout
```
src/HeatController/          controller source (Program.cs = entry point)
  Brain/                     pipeline stages; Tracking/ holds the Kalman tracker
  Config/                    interface_config.json model + our ControllerSettings
  Io/                        streaming CSV reader / writer
tests/HeatController.Tests/  xUnit tests
tools/                       bench.py, strict_check.py, stress.py, analyze_losses.py
docs/                        ALGORITHM.md, DECISIONS.md, results/
package/                     organizers' files, unmodified
```

## Assumptions (pending organizer answers)
- **Preferred target:** we use armor priority 1, 2, 3, 4, 5, which matches the practice data. Switch to
  `"Selection": "Score"` or change `ArmorPriority` if the rule is different.
- **Aim model:** straight line of sight to the target's current position, with no lead and no gravity, as in
  the practice evaluator. Set `UseLead` / `UseGravity` / `CompensateRobotVelocity` if the final evaluator
  scores a ballistic intercept.
- **Ammo and cooldown:** enforced internally regardless of whether `ammo_remaining` and
  `cooldown_remaining_s` update in the observations.
- **Acceleration limits:** always respected, except for safety stops, which go to zero immediately.

## Known limitations
- **Launcher range:** when the target is beyond the ±2.8 rad launcher yaw range, we clamp the aim. The drive
  law turns the chassis, but aim points are lost until it does. This is about 1.7 points per practice
  scenario, and unavoidable without breaking the limit.
- **Hidden preferred target:** while the preferred target is occluded or not detected, we keep reporting it
  as the selected track and coast on its prediction. We do not claim a different visible target, so
  selection credit is lost for those frames.
- **Boundary rule:** applied only while the robot is inside the field. The practice replay drives the robot
  outside the field, where blocking motion would only fight the reference.
- **No validation scenario yet:** the organizers' validation scenario was not in the package, so its
  `commands.csv` is not included yet.
