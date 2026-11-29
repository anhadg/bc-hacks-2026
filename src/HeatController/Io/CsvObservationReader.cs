using System.Globalization;
using System.Text;
using HeatController.Model;

namespace HeatController.Io;

/// <summary>
/// Streams observations.csv one row at a time. Columns are looked up by header name,
/// never by index, and every value is parsed defensively (bad cells become null).
/// </summary>
public sealed class CsvObservationReader : IDisposable
{
    private static readonly string[] TargetFields =
    {
        "track_id", "armor_id", "x_world_m", "y_world_m", "z_world_m", "velocity_x_world_mps",
        "velocity_y_world_mps", "confidence", "segmentation_area_px", "bbox_width_px",
        "bbox_height_px", "visible_fraction", "detection_age_ms", "valid",
    };

    private readonly StreamReader _reader;
    private readonly Dictionary<string, int> _columns = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _slotCount;
    private string[] _cells = Array.Empty<string>();

    public CsvObservationReader(string path, int maxTargets)
    {
        _reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string? header = _reader.ReadLine();
        if (header != null)
        {
            string[] names = SplitLine(header);
            for (int i = 0; i < names.Length; i++)
                _columns.TryAdd(names[i].Trim(), i);
        }

        // Read every slot the header actually contains; maxTargets is only a lower bound for the scan.
        int slots = 0;
        while (slots < Math.Max(maxTargets, 16)
               && (_columns.ContainsKey($"target_{slots}_valid") || _columns.ContainsKey($"target_{slots}_x_world_m")))
            slots++;
        _slotCount = slots;
    }

    /// <summary>Reads the next non-empty row, or returns null at end of file.</summary>
    public Observation? ReadNext()
    {
        string? line;
        do
        {
            line = _reader.ReadLine();
            if (line == null) return null;
        } while (line.Trim().Length == 0);

        _cells = SplitLine(line);
        var detections = new List<Detection>(_slotCount);
        for (int s = 0; s < _slotCount; s++)
        {
            string p = $"target_{s}_";
            if (!HasAnyValue(p)) continue;
            detections.Add(new Detection
            {
                Slot = s,
                TrackId = Long(p + "track_id"),
                ArmorId = Long(p + "armor_id"),
                X = Num(p + "x_world_m"),
                Y = Num(p + "y_world_m"),
                Z = Num(p + "z_world_m"),
                Vx = Num(p + "velocity_x_world_mps"),
                Vy = Num(p + "velocity_y_world_mps"),
                Confidence = Num(p + "confidence"),
                SegmentationAreaPx = Num(p + "segmentation_area_px"),
                BboxWidthPx = Num(p + "bbox_width_px"),
                BboxHeightPx = Num(p + "bbox_height_px"),
                VisibleFraction = Num(p + "visible_fraction"),
                AgeMs = Num(p + "detection_age_ms"),
                Valid = Bool(p + "valid") ?? false,
            });
        }

        return new Observation
        {
            ScenarioId = Str("scenario_id") ?? "",
            FrameIdRaw = Str("frame_id") ?? "",
            TimestampRaw = Str("timestamp_s") ?? "",
            FrameId = Long("frame_id"),
            TimestampS = Num("timestamp_s"),
            DtS = Num("dt_s"),
            MatchTimeRemainingS = Num("match_time_remaining_s"),
            SystemEnabled = Bool("system_enabled"),
            RobotX = Num("robot_x_world_m"),
            RobotY = Num("robot_y_world_m"),
            RobotYaw = Num("robot_yaw_world_rad"),
            VelocityXBody = Num("velocity_x_body_mps"),
            VelocityYBody = Num("velocity_y_body_mps"),
            AngularVelocityZ = Num("angular_velocity_z_radps"),
            LocalizationValid = Bool("localization_valid"),
            LocalizationAgeMs = Num("localization_age_ms"),
            LauncherYaw = Num("launcher_yaw_rad"),
            LauncherPitch = Num("launcher_pitch_rad"),
            ProjectileSpeed = Num("projectile_speed_mps"),
            ProjectileSpeedValid = Bool("projectile_speed_valid"),
            LauncherReady = Bool("launcher_ready"),
            FireReady = Bool("fire_ready"),
            CooldownRemainingS = Num("cooldown_remaining_s"),
            AmmoRemaining = Num("ammo_remaining"),
            LauncherFault = Bool("launcher_fault"),
            OperationMode = Str("operation_mode"),
            MovementAllowed = Bool("movement_allowed"),
            FiringAllowed = Bool("firing_allowed"),
            BoundaryDistanceM = Num("boundary_distance_m"),
            CollisionWarning = Bool("collision_warning"),
            EmergencyStop = Bool("emergency_stop"),
            SystemHealth = Str("system_health"),
            Detections = detections,
        };
    }

    public void Dispose() => _reader.Dispose();

    private bool HasAnyValue(string prefix)
    {
        foreach (string f in TargetFields)
            if (!string.IsNullOrWhiteSpace(Str(prefix + f))) return true;
        return false;
    }

    private string? Str(string column)
    {
        if (!_columns.TryGetValue(column, out int i) || i >= _cells.Length) return null;
        string v = _cells[i].Trim();
        return v.Length == 0 ? null : v;
    }

    private double? Num(string column)
    {
        string? s = Str(column);
        if (s == null) return null;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v)
            ? v
            : null;
    }

    private long? Long(string column)
    {
        double? v = Num(column);
        if (v == null || Math.Abs(v.Value) > 9e15) return null;
        return (long)Math.Round(v.Value);
    }

    private bool? Bool(string column)
    {
        string? s = Str(column);
        if (s == null) return null;
        switch (s.ToLowerInvariant())
        {
            case "1": case "true": case "yes": case "y": return true;
            case "0": case "false": case "no": case "n": return false;
        }
        double? v = Num(column);
        return v == null ? null : v.Value != 0;
    }

    /// <summary>Splits one CSV line, honouring double-quoted fields.</summary>
    internal static string[] SplitLine(string line)
    {
        if (line.IndexOf('"') < 0) return line.Split(',');
        var cells = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(c);
        }
        cells.Add(cell.ToString());
        return cells.ToArray();
    }
}
