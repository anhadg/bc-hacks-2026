# CLAUDE.md

Heat Robotics Challenge controller (C#, .NET 8). Full context, strategy and milestones: `PLAN.md`.

## Layout
- `src/HeatController/` — the controller. Entry point `Program.cs`. Pipeline in `Brain/Controller.cs`:
  Validate → Track → Select → Aim → Drive → Fire → SafetyGate → accel limit → Clamp.
- `tests/HeatController.Tests/` — xUnit tests (`dotnet test`).
- `tools/bench.py` — multi-seed bench (generate → run → official evaluate → strict check). `tools/strict_check.py` — extra rule checks.
- `package/` — organizers' files, never modify. Practice benchmark lives in `package/bench/autonomous_control_benchmark/autonomous_control_benchmark/`.
- `docs/results/` — saved bench summaries; `docs/DECISIONS.md` — decisions with evidence.
- `runs/` — generated scenarios and outputs (gitignored).

## Commands
```
dotnet build src/HeatController -c Release
dotnet test tests/HeatController.Tests
python tools/bench.py --label <name>               # tuning seeds 1-10, all difficulties
python tools/bench.py --label <name> --holdout     # seeds 101-110
python tools/bench.py --label baseline --baseline  # organizers' sample controller
```

## Rules
- Interface limits come from `interface_config.json` at runtime; never hard-code them. Our tunables live in `Config/ControllerSettings.cs` (optional `controller_settings.json` override).
- Never read ground_truth.csv from the controller.
- Parse with InvariantCulture; look columns up by header name.
- One valid output row per input row, always. Safety gate runs last and can only make commands safer.
- Tune on seeds 1-10; confirm on holdout 101-110 before keeping a change. Record decisions in `docs/DECISIONS.md`.
