using HeatController.Brain.Tracking;
using HeatController.Config;
using HeatController.Util;

namespace HeatController.Brain;

/// <summary>Launcher aim for one frame.</summary>
public readonly record struct AimSolution(double Yaw, double Pitch, double Distance, double AngleSigma, bool YawClamped);

/// <summary>
/// Computes launcher yaw (relative to the chassis) and pitch toward the selected track.
/// Base aim is straight line of sight. Optional lead (target and robot motion during the
/// projectile's flight) and gravity drop compensation are behind settings flags.
/// </summary>
public sealed class AimSolver
{
    private readonly InterfaceConfig _cfg;
    private readonly ControllerSettings _set;

    public AimSolver(InterfaceConfig cfg, ControllerSettings settings)
    {
        _cfg = cfg;
        _set = settings;
    }

    /// <summary>Projectile speed we always command (clamped to the interface range).</summary>
    public double ProjectileSpeed
        => Math.Clamp(_set.ProjectileSpeedCommand ?? _cfg.Launcher.ProjectileSpeedMaxMps,
                      _cfg.Launcher.ProjectileSpeedMinMps, _cfg.Launcher.ProjectileSpeedMaxMps);

    public AimSolution Solve(KalmanTrack target, FrameContext ctx)
    {
        double tx = target.X, ty = target.Y, tz = target.Z;
        double speed = ProjectileSpeed;

        if (_set.UseLead)
        {
            double rvx = target.Vx, rvy = target.Vy;
            if (_set.CompensateRobotVelocity) { rvx -= ctx.RobotVxWorld; rvy -= ctx.RobotVyWorld; }
            double flight = 0;
            for (int i = 0; i < 3; i++)
            {
                double lx = target.X + rvx * flight - ctx.RobotX, ly = target.Y + rvy * flight - ctx.RobotY;
                flight = Math.Sqrt(lx * lx + ly * ly + tz * tz) / speed;
            }
            tx = target.X + rvx * flight;
            ty = target.Y + rvy * flight;
        }

        double dx = tx - ctx.RobotX, dy = ty - ctx.RobotY;
        double dist = Math.Max(0.01, MathUtil.Hypot(dx, dy));
        double yaw = MathUtil.Wrap(Math.Atan2(dy, dx) - ctx.RobotYaw);
        double pitch = Math.Atan2(tz, dist);
        if (_set.UseGravity) pitch = BallisticPitch(dist, tz, speed) ?? pitch;

        var l = _cfg.Launcher;
        bool clamped = yaw < l.YawMinRad || yaw > l.YawMaxRad;
        double sigma = target.PositionSigma / dist;
        return new AimSolution(
            Math.Clamp(yaw, l.YawMinRad, l.YawMaxRad),
            Math.Clamp(pitch, l.PitchMinRad, l.PitchMaxRad),
            dist, sigma, clamped);
    }

    /// <summary>Low-arc launch angle hitting (d, z) at speed v, or null when out of range.</summary>
    private double? BallisticPitch(double d, double z, double v)
    {
        double g = _set.Gravity;
        double v2 = v * v;
        double root = v2 * v2 - g * (g * d * d + 2 * z * v2);
        if (root < 0 || d < 1e-6) return null;
        return Math.Atan((v2 - Math.Sqrt(root)) / (g * d));
    }
}
