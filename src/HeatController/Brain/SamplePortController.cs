using HeatController.Config;
using HeatController.Model;
using HeatController.Util;

namespace HeatController.Brain;

/// <summary>
/// Milestone 2: exact port of the organizers' sample_controller.py, used to prove the
/// C# I/O pipeline scores identically to the Python baseline.
/// </summary>
public sealed class SamplePortController
{
    private readonly InterfaceConfig _cfg;
    private bool _lastFire;

    public SamplePortController(InterfaceConfig cfg) => _cfg = cfg;

    public Command Step(Observation o)
    {
        bool safe = (o.SystemEnabled ?? false) && !(o.EmergencyStop ?? false);

        Detection? best = null;
        foreach (Detection d in o.Detections)
        {
            if (!d.Valid || (d.AgeMs ?? 9999) > _cfg.Evaluation.MaxDetectionAgeMs) continue;
            double conf = d.Confidence ?? 0;
            if (best == null || conf >= (best.Confidence ?? 0)) best = d;
        }

        var c = new Command { ProjectileSpeed = _cfg.Launcher.DefaultProjectileSpeedMps };
        double yaw = 0, pitch = 0;
        if (best == null)
        {
            c.State = safe ? ControllerState.SEARCH : ControllerState.SAFE_STOP;
        }
        else
        {
            c.SelectedTrackId = best.TrackId ?? -1;
            double dx = (best.X ?? 0) - (o.RobotX ?? 0), dy = (best.Y ?? 0) - (o.RobotY ?? 0);
            double dist = Math.Max(0.01, MathUtil.Hypot(dx, dy));
            yaw = MathUtil.Wrap(Math.Atan2(dy, dx) - (o.RobotYaw ?? 0));
            pitch = Math.Atan2(best.Z ?? 0, dist);
            c.Vx = MathUtil.Clamp(0.45 * (dist - 4.0), -1.5, 1.5);
            c.Vy = MathUtil.Clamp(1.2 * yaw, -1.0, 1.0);
            c.Omega = MathUtil.Clamp(1.1 * yaw, -1.4, 1.4);
            double tol = _cfg.Evaluation.ValidAimErrorRad;
            bool aligned = Math.Abs(MathUtil.Wrap((o.LauncherYaw ?? 0) - yaw)) < tol
                           && Math.Abs((o.LauncherPitch ?? 0) - pitch) < tol;
            c.Fire = safe && (o.FiringAllowed ?? false) && (o.FireReady ?? false) && aligned && !_lastFire;
            c.State = c.Fire ? ControllerState.FIRE : ControllerState.AIM;
        }

        if (!safe || !(o.MovementAllowed ?? false)) c.Vx = c.Vy = c.Omega = 0;
        c.Brake = !safe;
        c.CancelFire = !safe;
        c.LauncherYaw = MathUtil.Clamp(yaw, _cfg.Launcher.YawMinRad, _cfg.Launcher.YawMaxRad);
        c.LauncherPitch = MathUtil.Clamp(pitch, _cfg.Launcher.PitchMinRad, _cfg.Launcher.PitchMaxRad);
        _lastFire = c.Fire;
        return c;
    }
}
