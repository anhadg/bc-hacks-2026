using HeatController.Brain.Tracking;
using HeatController.Config;
using HeatController.Model;

namespace HeatController.Brain;

/// <summary>
/// Orchestrates one frame of the control pipeline and holds all state between frames:
/// Validate -> Track -> Select -> Aim -> Drive -> Fire -> SafetyGate -> Accel limit -> Clamp.
/// </summary>
public sealed class Controller
{
    private readonly InterfaceConfig _cfg;
    private readonly ControllerSettings _set;
    private readonly ObservationValidator _validator;
    private readonly TrackManager _tracks;
    private readonly TargetSelector _selector;
    private readonly AimSolver _aim;
    private readonly DriveController _drive;
    private readonly FireController _fire;

    private Command _previous = new();
    private double _holdYaw, _holdPitch;

    public Controller(InterfaceConfig cfg, ControllerSettings settings)
    {
        _cfg = cfg;
        _set = settings;
        _validator = new ObservationValidator(cfg, settings);
        _tracks = new TrackManager(settings);
        _selector = new TargetSelector(cfg, settings);
        _aim = new AimSolver(cfg, settings);
        _drive = new DriveController(cfg, settings);
        _fire = new FireController(cfg, settings);
    }

    public Command Step(Observation observation)
    {
        FrameContext ctx = _validator.Validate(observation);
        _tracks.Update(ctx);
        KalmanTrack? target = _selector.Select(_tracks, ctx);

        var cmd = new Command
        {
            SelectedTrackId = target?.ExternalTrackId ?? -1,
            ProjectileSpeed = _aim.ProjectileSpeed,
        };

        // Aim: track the target, otherwise hold the last aim (never snap back to zero).
        AimSolution? aim = target != null ? _aim.Solve(target, ctx) : null;
        bool holdAim = aim == null || (!ctx.Safety.Enabled && !_set.AimWhileDisabled);
        if (!holdAim)
        {
            _holdYaw = aim!.Value.Yaw;
            _holdPitch = aim.Value.Pitch;
        }
        cmd.LauncherYaw = _holdYaw;
        cmd.LauncherPitch = _holdPitch;

        _drive.Compute(target, ctx, cmd);

        FireReason reason = _fire.Decide(target, aim, ctx, cmd.LauncherYaw, cmd.LauncherPitch);
        cmd.Fire = reason == FireReason.Fired;

        GateResult gate = SafetyGate.Apply(ctx.Safety, cmd);
        if (!gate.ForcedStop && _set.LimitAcceleration)
            Limits.LimitAcceleration(cmd, _previous, ctx.Dt, _cfg);
        Limits.Clamp(cmd, _cfg);

        cmd.State = gate.StateOverride ?? Label(target, reason, cmd.Fire);
        _fire.Commit(cmd.Fire, ctx.Time);
        _previous = cmd.Clone();
        return cmd;
    }

    private static ControllerState Label(KalmanTrack? target, FireReason reason, bool fired)
    {
        if (fired) return ControllerState.FIRE;
        if (target == null) return ControllerState.SEARCH;
        if (!target.ObservedThisFrame) return ControllerState.TRACK;
        return reason is FireReason.Cooldown or FireReason.Pacing ? ControllerState.COOLDOWN : ControllerState.AIM;
    }
}
