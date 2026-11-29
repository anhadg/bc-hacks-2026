namespace HeatController.Brain;

/// <summary>A detection that passed validation, with its position shifted for detection age.</summary>
public sealed record CleanDetection(
    long? TrackId,
    long? ArmorId,
    double X,
    double Y,
    double? Z,
    double? Vx,
    double? Vy,
    double Confidence,
    double AgeMs);

/// <summary>Conservative interpretation of the safety columns for one frame.</summary>
public readonly record struct SafetyFlags(
    bool EmergencyStop,
    bool Enabled,
    bool MovementAllowed,
    bool FiringAllowed,
    bool FireReady,
    bool LauncherReady,
    bool LauncherFault,
    bool HealthFault,
    bool HealthDegraded,
    bool CollisionWarning)
{
    /// <summary>True when every launcher-side precondition for a shot holds.</summary>
    public bool CanFire => !EmergencyStop && Enabled && FiringAllowed && FireReady && LauncherReady
                           && !LauncherFault && !HealthFault;

    /// <summary>True when the drivetrain may move.</summary>
    public bool CanMove => !EmergencyStop && Enabled && MovementAllowed && !HealthFault;
}

/// <summary>Everything the pipeline needs about the current frame after validation.</summary>
public sealed class FrameContext
{
    public double Time { get; init; }
    public double Dt { get; init; }
    public double MatchTimeRemaining { get; init; }

    public double RobotX { get; init; }
    public double RobotY { get; init; }
    public double RobotYaw { get; init; }
    /// <summary>Robot velocity in the world frame (used for lead compensation).</summary>
    public double RobotVxWorld { get; init; }
    public double RobotVyWorld { get; init; }
    /// <summary>Pose was predicted rather than measured this frame (no firing).</summary>
    public bool PoseDegraded { get; init; }

    public double? LauncherYaw { get; init; }
    public double? LauncherPitch { get; init; }
    public double? CooldownRemainingS { get; init; }
    public double? AmmoRemaining { get; init; }

    public SafetyFlags Safety { get; init; }
    public IReadOnlyList<CleanDetection> Detections { get; init; } = Array.Empty<CleanDetection>();
}
