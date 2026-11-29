using System.Text.Json;
using System.Text.Json.Serialization;

namespace HeatController.Config;

/// <summary>
/// Typed view of the organizers' interface_config.json. Property names map to the JSON keys
/// through snake_case conversion (e.g. MaxVelocityXMps -> max_velocity_x_mps).
/// Defaults mirror the published file so a missing key never crashes the controller.
/// </summary>
public sealed class InterfaceConfig
{
    public string BenchmarkVersion { get; set; } = "unknown";
    public double ObservationRateHz { get; set; } = 20;
    public double ScenarioDurationS { get; set; } = 30;
    public int MaxTargets { get; set; } = 4;
    public FieldConfig Field { get; set; } = new();
    public DrivetrainConfig Drivetrain { get; set; } = new();
    public LauncherConfig Launcher { get; set; } = new();
    public EvaluationConfig Evaluation { get; set; } = new();

    /// <summary>Nominal frame period in seconds.</summary>
    [JsonIgnore]
    public double NominalDt => ObservationRateHz > 0 ? 1.0 / ObservationRateHz : 0.05;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static InterfaceConfig Load(string path)
    {
        string json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<InterfaceConfig>(json, Options) ?? new InterfaceConfig();
    }
}

public sealed class FieldConfig
{
    public double XMinM { get; set; } = -8;
    public double XMaxM { get; set; } = 8;
    public double YMinM { get; set; } = -5;
    public double YMaxM { get; set; } = 5;
}

public sealed class DrivetrainConfig
{
    public double MaxVelocityXMps { get; set; } = 3.0;
    public double MaxVelocityYMps { get; set; } = 3.0;
    public double MaxPlanarSpeedMps { get; set; } = 3.5;
    public double MaxAngularVelocityRadps { get; set; } = 6.0;
    public double MaxLinearAccelerationMps2 { get; set; } = 5.0;
    public double MaxAngularAccelerationRadps2 { get; set; } = 10.0;
}

public sealed class LauncherConfig
{
    public double YawMinRad { get; set; } = -2.8;
    public double YawMaxRad { get; set; } = 2.8;
    public double PitchMinRad { get; set; } = -0.15;
    public double PitchMaxRad { get; set; } = 0.75;
    public double MaxYawRateRadps { get; set; } = 4.0;
    public double MaxPitchRateRadps { get; set; } = 2.0;
    public double ProjectileSpeedMinMps { get; set; } = 10;
    public double ProjectileSpeedMaxMps { get; set; } = 30;
    public double DefaultProjectileSpeedMps { get; set; } = 20;
    public double CooldownS { get; set; } = 0.5;
    public int InitialAmmo { get; set; } = 20;
}

public sealed class EvaluationConfig
{
    public double MaxDetectionAgeMs { get; set; } = 250;
    public double ValidAimErrorRad { get; set; } = 0.06;
    public double DirectHitRadiusM { get; set; } = 0.3;
    public double CommandTimeoutS { get; set; } = 20;
    public Dictionary<string, double> Weights { get; set; } = new();
}
