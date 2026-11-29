using HeatController.Model;

namespace HeatController.Brain;

/// <summary>Outcome of the safety gate for one frame.</summary>
public readonly record struct GateResult(bool ForcedStop, ControllerState? StateOverride);

/// <summary>
/// Runs after every other stage and has the final say on motion and firing. It can only make a
/// command safer (stop, brake, suppress fire), never more aggressive.
/// </summary>
public static class SafetyGate
{
    public static GateResult Apply(SafetyFlags s, Command c)
    {
        ControllerState? state = null;
        bool stop = false;

        if (s.EmergencyStop)
        {
            stop = true;
            state = ControllerState.SAFE_STOP;
        }
        else if (!s.Enabled)
        {
            stop = true;
            state = ControllerState.DISABLED;
        }
        else if (s.HealthFault)
        {
            stop = true;
            state = ControllerState.FAULT;
        }
        else if (!s.MovementAllowed)
        {
            stop = true;
        }

        if (stop)
        {
            c.Vx = c.Vy = c.Omega = 0;
            c.Brake = true;
        }

        if (!s.CanFire)
        {
            c.Fire = false;
            c.CancelFire = true;
            if (state == null && s.LauncherFault) state = ControllerState.FAULT;
        }

        c.CommandValid = true;
        return new GateResult(stop, state);
    }
}
