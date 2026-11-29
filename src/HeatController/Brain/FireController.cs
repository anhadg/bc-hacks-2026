using HeatController.Brain.Tracking;
using HeatController.Config;

namespace HeatController.Brain;

/// <summary>Why the fire controller did or did not request a shot this frame.</summary>
public enum FireReason
{
    Fired,
    NoTarget,
    NotAllowed,
    StaleTarget,
    PoorEstimate,
    NotAligned,
    Cooldown,
    Pacing,
    OutOfAmmo,
    OutOfRange,
}

/// <summary>
/// Decides whether to request one projectile. A shot needs every launcher/safety precondition,
/// a fresh observation of a confirmed target, a small predicted aim uncertainty, a launcher that is
/// physically aligned with our command, internal cooldown and ammunition accounting that does
/// not depend on the observation columns updating, and a pacing rule that spreads the
/// magazine over the remaining match time. <see cref="Commit"/> must be called with the final
/// (post-safety-gate) fire value so the internal counters stay truthful.
/// </summary>
public sealed class FireController
{
    private readonly InterfaceConfig _cfg;
    private readonly ControllerSettings _set;
    private int _shotsFired;
    private double _lastShotTime = double.NegativeInfinity;
    private bool _lastFire;

    public FireController(InterfaceConfig cfg, ControllerSettings settings)
    {
        _cfg = cfg;
        _set = settings;
    }

    public int ShotsFired => _shotsFired;

    /// <summary>Ammo we believe is left: never more than the magazine minus our own shots.</summary>
    public double AmmoLeft(FrameContext ctx)
    {
        double internalAmmo = _cfg.Launcher.InitialAmmo - _shotsFired;
        return ctx.AmmoRemaining is double observed ? Math.Min(observed, internalAmmo) : internalAmmo;
    }

    public FireReason Decide(KalmanTrack? target, AimSolution? aim, FrameContext ctx, double cmdYaw, double cmdPitch)
    {
        if (target == null || aim == null) return FireReason.NoTarget;
        if (!ctx.Safety.CanFire || ctx.PoseDegraded) return FireReason.NotAllowed;

        double ammo = AmmoLeft(ctx);
        if (ammo < 1) return FireReason.OutOfAmmo;

        if (!target.Confirmed || !target.ObservedThisFrame || target.LastMeasAgeMs > _set.FireMaxAgeMs)
            return FireReason.StaleTarget;
        if (aim.Value.Distance > _set.MaxFireRange || aim.Value.YawClamped) return FireReason.OutOfRange;

        double tolerance = _cfg.Evaluation.ValidAimErrorRad * (ctx.Safety.HealthDegraded ? _set.DegradedTightening : 1.0);
        double predictedError = _set.AimSigmaK * aim.Value.AngleSigma + _set.AimModelMargin;
        if (predictedError > tolerance) return FireReason.PoorEstimate;

        if (ctx.LauncherYaw is not double ly || ctx.LauncherPitch is not double lp
            || Math.Abs(Util.MathUtil.Wrap(ly - cmdYaw)) > _set.AlignTolerance
            || Math.Abs(lp - cmdPitch) > _set.AlignTolerance)
            return FireReason.NotAligned;

        double sinceShot = ctx.Time - _lastShotTime;
        bool launcherCooling = ctx.CooldownRemainingS is double cd && cd > 0;
        if (launcherCooling || _lastFire || sinceShot < _cfg.Launcher.CooldownS + ctx.Dt) return FireReason.Cooldown;

        bool excellent = predictedError <= _set.ExcellentSigmaRatio * tolerance;
        double pacingInterval = _set.PacingFactor * Math.Max(0.0, ctx.MatchTimeRemaining) / ammo;
        if (!excellent && sinceShot < pacingInterval) return FireReason.Pacing;

        return FireReason.Fired;
    }

    /// <summary>Record the fire value that was actually written for this frame.</summary>
    public void Commit(bool fired, double time)
    {
        if (fired && !_lastFire)
        {
            _shotsFired++;
            _lastShotTime = time;
        }
        _lastFire = fired;
    }
}
