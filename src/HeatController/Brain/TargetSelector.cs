using HeatController.Brain.Tracking;
using HeatController.Config;
using HeatController.Util;

namespace HeatController.Brain;

/// <summary>
/// Chooses which confirmed track to engage and keeps that choice stable. The current target is
/// kept until it has been unseen for <see cref="ControllerSettings.SwitchAfterLostSeconds"/>, or a
/// challenger has been clearly better for <see cref="ControllerSettings.SwitchConfirmFrames"/>
/// consecutive frames.
/// </summary>
public sealed class TargetSelector
{
    private readonly InterfaceConfig _cfg;
    private readonly ControllerSettings _set;
    private int? _currentId;
    private int? _challengerId;
    private int _challengerFrames;

    public TargetSelector(InterfaceConfig cfg, ControllerSettings settings)
    {
        _cfg = cfg;
        _set = settings;
    }

    public KalmanTrack? Select(TrackManager tracks, FrameContext ctx)
    {
        KalmanTrack? current = _currentId is int id ? tracks.Find(id) : null;
        if (current != null && ctx.Time - current.LastSeenTime > _set.SwitchAfterLostSeconds) current = null;

        // Best candidate among confirmed tracks that are currently visible.
        KalmanTrack? best = null;
        double bestRank = double.MaxValue;
        foreach (KalmanTrack t in tracks.Tracks)
        {
            if (!t.Confirmed || !t.ObservedThisFrame) continue;
            double r = Rank(t, ctx);
            if (r < bestRank || (r == bestRank && best != null && t.Id < best.Id)) { best = t; bestRank = r; }
        }

        if (current == null && best == null && _set.AimAtTentativeTracks)
        {
            // Nothing confirmed yet (e.g. the first frames): point at the best fresh tentative track so
            // aim and drive start immediately. It is not remembered as the target, and the fire
            // controller still requires a confirmed track.
            KalmanTrack? tentative = null;
            double tentativeRank = double.MaxValue;
            foreach (KalmanTrack t in tracks.Tracks)
            {
                if (t.Confirmed || !t.ObservedThisFrame) continue;
                double r = Rank(t, ctx);
                if (r < tentativeRank) { tentative = t; tentativeRank = r; }
            }
            return tentative;
        }

        if (current == null)
        {
            _currentId = best?.Id;
            _challengerId = null;
            _challengerFrames = 0;
            return best;
        }

        // Challenger logic: switch only after a sustained, clear advantage.
        if (best != null && best.Id != current.Id && bestRank < Rank(current, ctx) - _set.SwitchMargin)
        {
            _challengerFrames = _challengerId == best.Id ? _challengerFrames + 1 : 1;
            _challengerId = best.Id;
            if (_challengerFrames >= _set.SwitchConfirmFrames)
            {
                _currentId = best.Id;
                _challengerId = null;
                _challengerFrames = 0;
                return best;
            }
        }
        else
        {
            _challengerId = null;
            _challengerFrames = 0;
        }
        return current;
    }

    /// <summary>Lower is better. Armor priority dominates (integer steps); the score breaks ties.</summary>
    private double Rank(KalmanTrack t, FrameContext ctx)
    {
        double score = Score(t, ctx); // in [0, 1], higher is better
        if (_set.Selection == SelectionPolicy.Score) return 1.0 - score;

        int priority = _set.ArmorPriority.Length;
        if (t.VotedArmorId is long armor)
        {
            int idx = Array.IndexOf(_set.ArmorPriority, armor);
            if (idx >= 0) priority = idx;
        }
        return priority + 0.5 * (1.0 - score);
    }

    private double Score(KalmanTrack t, FrameContext ctx)
    {
        double dx = t.X - ctx.RobotX, dy = t.Y - ctx.RobotY;
        double dist = MathUtil.Hypot(dx, dy);
        double yaw = MathUtil.Wrap(Math.Atan2(dy, dx) - ctx.RobotYaw);
        bool reachable = yaw >= _cfg.Launcher.YawMinRad && yaw <= _cfg.Launcher.YawMaxRad;

        double distScore = 1.0 / (1.0 + dist / 4.0);
        double stability = Math.Min(1.0, t.Hits / 20.0);
        double speedScore = 1.0 / (1.0 + t.Speed);
        return _set.ScoreWeightDistance * distScore
             + _set.ScoreWeightConfidence * Math.Clamp(t.Confidence, 0, 1)
             + _set.ScoreWeightStability * stability
             + _set.ScoreWeightSpeed * speedScore
             + _set.ScoreWeightReachable * (reachable ? 1.0 : 0.0);
    }
}
