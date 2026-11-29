using HeatController.Brain;
using HeatController.Config;
using HeatController.Model;
using Xunit;

namespace HeatController.Tests;

public class SafetyTests
{
    private static readonly InterfaceConfig Cfg = new();

    private static SafetyFlags AllOk => new(
        EmergencyStop: false, Enabled: true, MovementAllowed: true, FiringAllowed: true, FireReady: true,
        LauncherReady: true, LauncherFault: false, HealthFault: false, HealthDegraded: false, CollisionWarning: false);

    private static Command Aggressive() => new()
    {
        Vx = 2, Vy = -2, Omega = 3, Fire = true, LauncherYaw = 1, LauncherPitch = 0.2, ProjectileSpeed = 20,
    };

    [Fact]
    public void EmergencyStop_StopsBrakesAndSuppressesFire()
    {
        var c = Aggressive();
        var r = SafetyGate.Apply(AllOk with { EmergencyStop = true }, c);
        Assert.True(r.ForcedStop);
        Assert.Equal(ControllerState.SAFE_STOP, r.StateOverride);
        Assert.Equal(0, c.Vx); Assert.Equal(0, c.Vy); Assert.Equal(0, c.Omega);
        Assert.True(c.Brake); Assert.False(c.Fire); Assert.True(c.CancelFire);
    }

    [Fact]
    public void Disabled_StopsAndLabelsDisabled()
    {
        var c = Aggressive();
        var r = SafetyGate.Apply(AllOk with { Enabled = false }, c);
        Assert.Equal(ControllerState.DISABLED, r.StateOverride);
        Assert.Equal(0, c.Vx); Assert.False(c.Fire); Assert.True(c.Brake);
    }

    [Fact]
    public void MovementForbidden_StopsButMayFire()
    {
        var c = Aggressive();
        SafetyGate.Apply(AllOk with { MovementAllowed = false }, c);
        Assert.Equal(0, c.Vx); Assert.Equal(0, c.Omega);
        Assert.True(c.Fire);
    }

    [Fact]
    public void FiringForbidden_SuppressesFireButKeepsMotion()
    {
        var c = Aggressive();
        SafetyGate.Apply(AllOk with { FiringAllowed = false }, c);
        Assert.False(c.Fire); Assert.True(c.CancelFire);
        Assert.Equal(2, c.Vx);
    }

    [Fact]
    public void LauncherFault_SuppressesFire()
    {
        var c = Aggressive();
        var r = SafetyGate.Apply(AllOk with { LauncherFault = true }, c);
        Assert.False(c.Fire);
        Assert.Equal(ControllerState.FAULT, r.StateOverride);
    }

    [Fact]
    public void Clamp_NeverExceedsAnyLimit_RandomAndPathologicalInputs()
    {
        var rng = new Random(1234);
        double[] specials = { double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, -double.MaxValue, 0, 1e-300 };
        double Pick() => rng.NextDouble() < 0.2 ? specials[rng.Next(specials.Length)] : (rng.NextDouble() - 0.5) * 100;

        var d = Cfg.Drivetrain;
        var l = Cfg.Launcher;
        for (int i = 0; i < 20000; i++)
        {
            var c = new Command
            {
                Vx = Pick(), Vy = Pick(), Omega = Pick(), LauncherYaw = Pick(), LauncherPitch = Pick(), ProjectileSpeed = Pick(),
            };
            Limits.Clamp(c, Cfg);
            Assert.True(double.IsFinite(c.Vx) && double.IsFinite(c.Vy) && double.IsFinite(c.Omega));
            Assert.InRange(Math.Abs(c.Vx), 0, d.MaxVelocityXMps);
            Assert.InRange(Math.Abs(c.Vy), 0, d.MaxVelocityYMps);
            Assert.InRange(Math.Sqrt(c.Vx * c.Vx + c.Vy * c.Vy), 0, d.MaxPlanarSpeedMps);
            Assert.InRange(Math.Abs(c.Omega), 0, d.MaxAngularVelocityRadps);
            Assert.InRange(c.LauncherYaw, l.YawMinRad, l.YawMaxRad);
            Assert.InRange(c.LauncherPitch, l.PitchMinRad, l.PitchMaxRad);
            Assert.InRange(c.ProjectileSpeed, l.ProjectileSpeedMinMps, l.ProjectileSpeedMaxMps);
            Assert.True(c.CommandValid);
        }
    }

    [Fact]
    public void AccelerationLimit_BoundsPerFrameChange()
    {
        var prev = new Command { Vx = 0, Vy = 0, Omega = 0 };
        var c = new Command { Vx = 3, Vy = 3, Omega = 6 };
        Limits.LimitAcceleration(c, prev, 0.05, Cfg);
        Assert.True(Math.Sqrt(c.Vx * c.Vx + c.Vy * c.Vy) <= Cfg.Drivetrain.MaxLinearAccelerationMps2 * 0.05 + 1e-12);
        Assert.True(Math.Abs(c.Omega) <= Cfg.Drivetrain.MaxAngularAccelerationRadps2 * 0.05 + 1e-12);
    }
}
