using HeatController.Config;
using HeatController.Model;
using HeatController.Util;

namespace HeatController.Brain;

/// <summary>Final clamp of every command field to the published interface limits.</summary>
public static class Limits
{
    public static void Clamp(Command c, InterfaceConfig cfg)
    {
        var d = cfg.Drivetrain;
        var l = cfg.Launcher;
        c.Vx = MathUtil.SafeClamp(c.Vx, -d.MaxVelocityXMps, d.MaxVelocityXMps);
        c.Vy = MathUtil.SafeClamp(c.Vy, -d.MaxVelocityYMps, d.MaxVelocityYMps);
        c.Omega = MathUtil.SafeClamp(c.Omega, -d.MaxAngularVelocityRadps, d.MaxAngularVelocityRadps);
        double planar = MathUtil.Hypot(c.Vx, c.Vy);
        if (planar > d.MaxPlanarSpeedMps && planar > 0)
        {
            // Scale slightly under the limit so float rounding can never push it over.
            double k = d.MaxPlanarSpeedMps / planar * (1 - 1e-9);
            c.Vx *= k;
            c.Vy *= k;
        }
        c.LauncherYaw = MathUtil.SafeClamp(c.LauncherYaw, l.YawMinRad, l.YawMaxRad);
        c.LauncherPitch = MathUtil.SafeClamp(c.LauncherPitch, l.PitchMinRad, l.PitchMaxRad);
        c.ProjectileSpeed = MathUtil.SafeClamp(c.ProjectileSpeed, l.ProjectileSpeedMinMps, l.ProjectileSpeedMaxMps,
                                               l.DefaultProjectileSpeedMps);
        c.CommandValid = true;
    }

    /// <summary>
    /// Limits the change from the previous drive command to what the acceleration limits allow
    /// in <paramref name="dt"/> seconds (planar change as a vector, yaw rate separately).
    /// </summary>
    public static void LimitAcceleration(Command c, Command previous, double dt, InterfaceConfig cfg)
    {
        if (dt <= 0) return;
        double maxDv = cfg.Drivetrain.MaxLinearAccelerationMps2 * dt;
        double dvx = c.Vx - previous.Vx, dvy = c.Vy - previous.Vy;
        double dv = MathUtil.Hypot(dvx, dvy);
        if (dv > maxDv && dv > 0)
        {
            double k = maxDv / dv * (1 - 1e-9);
            c.Vx = previous.Vx + dvx * k;
            c.Vy = previous.Vy + dvy * k;
        }
        double maxDw = cfg.Drivetrain.MaxAngularAccelerationRadps2 * dt * (1 - 1e-9);
        c.Omega = MathUtil.StepToward(previous.Omega, c.Omega, maxDw);
    }
}
