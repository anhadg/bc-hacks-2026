using System.Text.Json;

namespace HeatController.Config;

public enum SelectionPolicy
{
    /// <summary>Pick the track whose voted armor ID comes first in <see cref="ControllerSettings.ArmorPriority"/>; score breaks ties.</summary>
    ArmorPriority,
    /// <summary>Pick the track with the best weighted score (distance, confidence, stability, speed, reachability).</summary>
    Score,
}

/// <summary>
/// Our own tunables. Every value has a default here; an optional controller_settings.json
/// (PascalCase keys, any subset) overrides them. Interface limits never live here: they
/// always come from interface_config.json.
/// </summary>
public sealed class ControllerSettings
{
    // --- Observation validation ---
    public double MinConfidence { get; set; } = 0.58;
    public double MinVisibleFraction { get; set; } = 0.5;
    /// <summary>Shift delayed detections forward by velocity x age.</summary>
    public bool CompensateDetectionAge { get; set; } = true;

    // --- Tracking (constant-velocity Kalman filter per track) ---
    public double MeasPosSigma { get; set; } = 0.08;
    public double MeasVelSigma { get; set; } = 0.10;
    public double ProcessAccelSigma { get; set; } = 0.6;
    public double ZSmoothing { get; set; } = 0.15;
    public double GateBase { get; set; } = 0.6;
    public double GateSpeedFactor { get; set; } = 1.0;
    public int ConfirmHits { get; set; } = 2;
    public int ConfirmWindowFrames { get; set; } = 5;
    public double MaxCoastSeconds { get; set; } = 2.0;

    // --- Target selection ---
    public SelectionPolicy Selection { get; set; } = SelectionPolicy.ArmorPriority;
    public long[] ArmorPriority { get; set; } = { 1, 2, 3, 4, 5 };
    /// <summary>When no confirmed track exists, aim (never fire) at the best tentative one.</summary>
    public bool AimAtTentativeTracks { get; set; } = true;
    public double SwitchAfterLostSeconds { get; set; } = 1.5;
    public double SwitchMargin { get; set; } = 0.15;
    public int SwitchConfirmFrames { get; set; } = 5;
    public double ScoreWeightDistance { get; set; } = 0.35;
    public double ScoreWeightConfidence { get; set; } = 0.25;
    public double ScoreWeightStability { get; set; } = 0.2;
    public double ScoreWeightSpeed { get; set; } = 0.1;
    public double ScoreWeightReachable { get; set; } = 0.1;

    // --- Aim ---
    public bool UseLead { get; set; } = false;
    public bool UseGravity { get; set; } = false;
    public bool CompensateRobotVelocity { get; set; } = false;
    public double Gravity { get; set; } = 9.81;
    /// <summary>Projectile speed to command; null means the interface maximum.</summary>
    public double? ProjectileSpeedCommand { get; set; } = null;

    // --- Drive ---
    public double DriveKx { get; set; } = 0.45;
    public double Standoff { get; set; } = 4.0;
    public double VxCap { get; set; } = 1.5;
    public double DriveKy { get; set; } = 1.2;
    public double VyCap { get; set; } = 1.0;
    public double DriveKw { get; set; } = 1.1;
    public double WCap { get; set; } = 1.4;
    /// <summary>Under a collision warning: maximum forward (+x) speed and maximum planar speed.</summary>
    public double CollisionMaxForward { get; set; } = 0.0;
    public double CollisionMaxSpeed { get; set; } = 0.8;
    public double BoundaryMargin { get; set; } = 0.75;
    /// <summary>
    /// Only enforce the boundary rule while the pose is inside the field. The practice replay drives
    /// the robot far outside the field (non-physical data); blocking motion there only costs score.
    /// </summary>
    public bool BoundaryOnlyInsideField { get; set; } = true;
    public bool LimitAcceleration { get; set; } = true;

    // --- Fire ---
    public double FireMaxAgeMs { get; set; } = 100;
    public double AimSigmaK { get; set; } = 2.0;
    public double AimModelMargin { get; set; } = 0.01;
    public double AlignTolerance { get; set; } = 0.04;
    public double PacingFactor { get; set; } = 0.7;
    public double ExcellentSigmaRatio { get; set; } = 0.5;
    public double MaxFireRange { get; set; } = 12.0;
    public double DegradedTightening { get; set; } = 0.7;
    /// <summary>Hold the launcher aim and keep tracking while disabled (true) or zero the aim (false).</summary>
    public bool AimWhileDisabled { get; set; } = true;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    /// <summary>Loads settings from <paramref name="path"/> if it exists, otherwise returns defaults.</summary>
    public static ControllerSettings LoadOrDefault(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new ControllerSettings();
        return JsonSerializer.Deserialize<ControllerSettings>(File.ReadAllText(path), Options) ?? new ControllerSettings();
    }
}
