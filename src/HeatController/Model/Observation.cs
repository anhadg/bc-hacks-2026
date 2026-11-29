namespace HeatController.Model;

/// <summary>
/// One parsed observation row. Every numeric field is nullable: null means the cell was
/// missing, empty, non-numeric or non-finite. Consumers decide how to treat missing data.
/// </summary>
public sealed class Observation
{
    // Identification (raw strings are echoed back so IDs match the input exactly).
    public string ScenarioId { get; init; } = "";
    public string FrameIdRaw { get; init; } = "";
    public string TimestampRaw { get; init; } = "";
    public long? FrameId { get; init; }
    public double? TimestampS { get; init; }
    public double? DtS { get; init; }
    public double? MatchTimeRemainingS { get; init; }
    public bool? SystemEnabled { get; init; }

    // Drivetrain state.
    public double? RobotX { get; init; }
    public double? RobotY { get; init; }
    public double? RobotYaw { get; init; }
    public double? VelocityXBody { get; init; }
    public double? VelocityYBody { get; init; }
    public double? AngularVelocityZ { get; init; }
    public bool? LocalizationValid { get; init; }
    public double? LocalizationAgeMs { get; init; }

    // Launcher state.
    public double? LauncherYaw { get; init; }
    public double? LauncherPitch { get; init; }
    public double? ProjectileSpeed { get; init; }
    public bool? ProjectileSpeedValid { get; init; }
    public bool? LauncherReady { get; init; }
    public bool? FireReady { get; init; }
    public double? CooldownRemainingS { get; init; }
    public double? AmmoRemaining { get; init; }
    public bool? LauncherFault { get; init; }

    // Safety and operating state.
    public string? OperationMode { get; init; }
    public bool? MovementAllowed { get; init; }
    public bool? FiringAllowed { get; init; }
    public double? BoundaryDistanceM { get; init; }
    public bool? CollisionWarning { get; init; }
    public bool? EmergencyStop { get; init; }
    public string? SystemHealth { get; init; }

    /// <summary>All populated target slots, in file order (order is not stable between frames).</summary>
    public IReadOnlyList<Detection> Detections { get; init; } = Array.Empty<Detection>();
}

/// <summary>One target slot from an observation row.</summary>
public sealed class Detection
{
    public int Slot { get; init; }
    public long? TrackId { get; init; }
    public long? ArmorId { get; init; }
    public double? X { get; init; }
    public double? Y { get; init; }
    public double? Z { get; init; }
    public double? Vx { get; init; }
    public double? Vy { get; init; }
    public double? Confidence { get; init; }
    public double? SegmentationAreaPx { get; init; }
    public double? BboxWidthPx { get; init; }
    public double? BboxHeightPx { get; init; }
    public double? VisibleFraction { get; init; }
    public double? AgeMs { get; init; }
    public bool Valid { get; init; }
}
