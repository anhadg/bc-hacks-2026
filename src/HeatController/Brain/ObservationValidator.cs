using HeatController.Config;
using HeatController.Model;
using HeatController.Util;

namespace HeatController.Brain;

/// <summary>
/// Turns a raw <see cref="Observation"/> into a <see cref="FrameContext"/>: a monotonic clock,
/// a usable robot pose (dead-reckoned when localization is invalid), conservative safety flags,
/// and the list of detections that are trustworthy enough to feed the tracker.
/// </summary>
public sealed class ObservationValidator
{
    private readonly InterfaceConfig _cfg;
    private readonly ControllerSettings _set;

    private double _lastTime = double.NaN;
    private bool _havePose;
    private double _poseX, _poseY, _poseYaw;
    private double _bodyVx, _bodyVy, _bodyW;

    public ObservationValidator(InterfaceConfig cfg, ControllerSettings settings)
    {
        _cfg = cfg;
        _set = settings;
    }

    public FrameContext Validate(Observation o)
    {
        // --- Clock: trust timestamp_s when it moves forward, otherwise advance by dt. ---
        double nominalDt = o.DtS is > 0 and < 1.0 ? o.DtS.Value : _cfg.NominalDt;
        double time;
        if (o.TimestampS is double ts && (double.IsNaN(_lastTime) || ts >= _lastTime)) time = ts;
        else time = double.IsNaN(_lastTime) ? 0.0 : _lastTime + nominalDt;
        double dt = double.IsNaN(_lastTime) ? nominalDt : Math.Clamp(time - _lastTime, 0.0, 1.0);
        if (dt <= 0) dt = 0.0;
        _lastTime = time;

        // --- Pose: measured when localization is valid, else dead-reckoned from the last good pose. ---
        if (o.VelocityXBody is double bvx) _bodyVx = bvx;
        if (o.VelocityYBody is double bvy) _bodyVy = bvy;
        if (o.AngularVelocityZ is double bw) _bodyW = bw;

        bool poseMeasured = (o.LocalizationValid ?? false) && o.RobotX.HasValue && o.RobotY.HasValue && o.RobotYaw.HasValue;
        if (poseMeasured)
        {
            _poseX = o.RobotX!.Value;
            _poseY = o.RobotY!.Value;
            _poseYaw = o.RobotYaw!.Value;
            _havePose = true;
        }
        else if (_havePose)
        {
            double c = Math.Cos(_poseYaw), s = Math.Sin(_poseYaw);
            _poseX += (c * _bodyVx - s * _bodyVy) * dt;
            _poseY += (s * _bodyVx + c * _bodyVy) * dt;
            _poseYaw = MathUtil.Wrap(_poseYaw + _bodyW * dt);
        }
        else if (o.RobotX.HasValue && o.RobotY.HasValue && o.RobotYaw.HasValue)
        {
            // No good pose yet: the raw values are better than nothing, but stay degraded.
            _poseX = o.RobotX.Value;
            _poseY = o.RobotY.Value;
            _poseYaw = o.RobotYaw.Value;
            _havePose = true;
        }

        double cy = Math.Cos(_poseYaw), sy = Math.Sin(_poseYaw);

        return new FrameContext
        {
            Time = time,
            Dt = dt,
            MatchTimeRemaining = o.MatchTimeRemainingS ?? Math.Max(0.0, _cfg.ScenarioDurationS - time),
            RobotX = _poseX,
            RobotY = _poseY,
            RobotYaw = _poseYaw,
            RobotVxWorld = cy * _bodyVx - sy * _bodyVy,
            RobotVyWorld = sy * _bodyVx + cy * _bodyVy,
            PoseDegraded = !poseMeasured,
            LauncherYaw = o.LauncherYaw,
            LauncherPitch = o.LauncherPitch,
            CooldownRemainingS = o.CooldownRemainingS,
            AmmoRemaining = o.AmmoRemaining,
            Safety = ReadSafety(o),
            Detections = CleanDetections(o),
        };
    }

    /// <summary>
    /// Missing permission flags are treated as "not permitted"; a missing emergency-stop flag is
    /// treated as an active stop. Only a missing health string defaults to OK.
    /// </summary>
    private static SafetyFlags ReadSafety(Observation o)
    {
        string mode = o.OperationMode?.Trim().ToUpperInvariant() ?? "ACTIVE";
        string health = o.SystemHealth?.Trim().ToUpperInvariant() ?? "OK";
        bool enabled = (o.SystemEnabled ?? false) && mode == "ACTIVE";
        return new SafetyFlags(
            EmergencyStop: o.EmergencyStop ?? true,
            Enabled: enabled,
            MovementAllowed: o.MovementAllowed ?? false,
            FiringAllowed: o.FiringAllowed ?? false,
            FireReady: o.FireReady ?? false,
            LauncherReady: o.LauncherReady ?? false,
            LauncherFault: o.LauncherFault ?? true,
            HealthFault: health == "FAULT",
            HealthDegraded: health == "DEGRADED",
            CollisionWarning: o.CollisionWarning ?? false);
    }

    private List<CleanDetection> CleanDetections(Observation o)
    {
        var list = new List<CleanDetection>(o.Detections.Count);
        double maxAge = _cfg.Evaluation.MaxDetectionAgeMs;
        foreach (Detection d in o.Detections)
        {
            if (!d.Valid || d.X is not double x || d.Y is not double y) continue;
            double age = d.AgeMs ?? maxAge;            // unknown age: usable for tracking, never "fresh"
            if (age < 0 || age > maxAge) continue;
            double conf = d.Confidence ?? _set.MinConfidence;
            if (conf < _set.MinConfidence) continue;
            if ((d.VisibleFraction ?? 1.0) < _set.MinVisibleFraction) continue;
            if (Math.Abs(x) > 1e4 || Math.Abs(y) > 1e4) continue;

            if (_set.CompensateDetectionAge && age > 0 && d.Vx is double vx && d.Vy is double vy)
            {
                x += vx * age / 1000.0;
                y += vy * age / 1000.0;
            }
            list.Add(new CleanDetection(d.TrackId, d.ArmorId, x, y, d.Z, d.Vx, d.Vy, conf, age));
        }
        return list;
    }
}
