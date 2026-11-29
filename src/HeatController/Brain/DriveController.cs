using HeatController.Brain.Tracking;
using HeatController.Config;
using HeatController.Model;
using HeatController.Util;

namespace HeatController.Brain;

/// <summary>
/// Body-frame drive commands. A proportional law closes range to a standoff distance and turns
/// toward the target; collision warnings and field boundaries then restrict it.
/// Acceleration limiting and the final clamp happen in <see cref="Controller"/> so that safety
/// stops can bypass the ramp.
/// </summary>
public sealed class DriveController
{
    private readonly InterfaceConfig _cfg;
    private readonly ControllerSettings _set;

    public DriveController(InterfaceConfig cfg, ControllerSettings settings)
    {
        _cfg = cfg;
        _set = settings;
    }

    public void Compute(KalmanTrack? target, FrameContext ctx, Command c)
    {
        c.Vx = c.Vy = c.Omega = 0;
        if (target != null)
        {
            double dx = target.X - ctx.RobotX, dy = target.Y - ctx.RobotY;
            double dist = Math.Max(0.01, MathUtil.Hypot(dx, dy));
            double bearing = MathUtil.Wrap(Math.Atan2(dy, dx) - ctx.RobotYaw);
            c.Vx = MathUtil.Clamp(_set.DriveKx * (dist - _set.Standoff), -_set.VxCap, _set.VxCap);
            c.Vy = MathUtil.Clamp(_set.DriveKy * bearing, -_set.VyCap, _set.VyCap);
            c.Omega = MathUtil.Clamp(_set.DriveKw * bearing, -_set.WCap, _set.WCap);
        }

        if (ctx.Safety.CollisionWarning)
        {
            c.Vx = Math.Min(c.Vx, _set.CollisionMaxForward);
            double planar = MathUtil.Hypot(c.Vx, c.Vy);
            if (planar > _set.CollisionMaxSpeed)
            {
                double k = _set.CollisionMaxSpeed / planar;
                c.Vx *= k;
                c.Vy *= k;
            }
        }

        ApplyBoundary(ctx, c);
    }

    /// <summary>Near a field edge, remove the world-frame velocity component pointing at that edge.</summary>
    private void ApplyBoundary(FrameContext ctx, Command c)
    {
        var f = _cfg.Field;
        bool inside = ctx.RobotX >= f.XMinM && ctx.RobotX <= f.XMaxM && ctx.RobotY >= f.YMinM && ctx.RobotY <= f.YMaxM;
        if (_set.BoundaryOnlyInsideField && !inside) return;
        double cos = Math.Cos(ctx.RobotYaw), sin = Math.Sin(ctx.RobotYaw);
        double wx = cos * c.Vx - sin * c.Vy;
        double wy = sin * c.Vx + cos * c.Vy;
        double m = _set.BoundaryMargin;
        bool blockX = (ctx.RobotX - f.XMinM < m && wx < 0) || (f.XMaxM - ctx.RobotX < m && wx > 0);
        bool blockY = (ctx.RobotY - f.YMinM < m && wy < 0) || (f.YMaxM - ctx.RobotY < m && wy > 0);
        if (!blockX && !blockY) return;
        if (blockX) wx = 0;
        if (blockY) wy = 0;
        c.Vx = cos * wx + sin * wy;
        c.Vy = -sin * wx + cos * wy;
    }
}
