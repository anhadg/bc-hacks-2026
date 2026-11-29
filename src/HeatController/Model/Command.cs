namespace HeatController.Model;

/// <summary>Controller state labels written to the controller_state column.</summary>
public enum ControllerState
{
    DISABLED,
    SEARCH,
    TRACK,
    POSITION,
    AIM,
    FIRE,
    COOLDOWN,
    SAFE_STOP,
    FAULT,
}

/// <summary>One output row of commands.csv (identification columns are added by the writer).</summary>
public sealed class Command
{
    public ControllerState State { get; set; } = ControllerState.SEARCH;
    public long SelectedTrackId { get; set; } = -1;
    public bool CommandValid { get; set; } = true;
    public double Vx { get; set; }
    public double Vy { get; set; }
    public double Omega { get; set; }
    public bool Brake { get; set; }
    public double LauncherYaw { get; set; }
    public double LauncherPitch { get; set; }
    public double ProjectileSpeed { get; set; }
    public bool Fire { get; set; }
    public bool CancelFire { get; set; }

    public Command Clone() => (Command)MemberwiseClone();
}
