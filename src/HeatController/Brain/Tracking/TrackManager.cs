using HeatController.Config;

namespace HeatController.Brain.Tracking;

/// <summary>
/// Maintains the set of target tracks. Each frame: predict every track to the current time,
/// associate detections to tracks by position (greedy nearest neighbour inside a gate, with the
/// external track ID only as a tie-breaking hint), start tentative tracks for leftovers, and
/// delete tracks that coasted too long or never confirmed.
/// </summary>
public sealed class TrackManager
{
    /// <summary>Cost multiplier when a detection carries the same external track ID as the track.</summary>
    private const double SameIdCostFactor = 0.5;

    private readonly ControllerSettings _set;
    private readonly List<KalmanTrack> _tracks = new();
    private int _nextId = 1;

    public TrackManager(ControllerSettings settings) => _set = settings;

    public IReadOnlyList<KalmanTrack> Tracks => _tracks;

    public KalmanTrack? Find(int id) => _tracks.Find(t => t.Id == id);

    public void Update(FrameContext ctx)
    {
        foreach (KalmanTrack t in _tracks) t.Predict(ctx.Dt);

        // Build every gated (track, detection) pair, then match greedily by cost.
        var pairs = new List<(double Cost, KalmanTrack Track, int Det)>();
        for (int j = 0; j < ctx.Detections.Count; j++)
        {
            CleanDetection d = ctx.Detections[j];
            foreach (KalmanTrack t in _tracks)
            {
                double dist = Math.Sqrt((d.X - t.X) * (d.X - t.X) + (d.Y - t.Y) * (d.Y - t.Y));
                double coast = Math.Max(0.0, ctx.Time - t.LastSeenTime);
                double gate = _set.GateBase + _set.GateSpeedFactor * t.Speed * coast + 3.0 * t.PositionSigma;
                if (dist > gate) continue;
                double cost = dist / gate;
                if (d.TrackId is long tid && tid == t.ExternalTrackId) cost *= SameIdCostFactor;
                pairs.Add((cost, t, j));
            }
        }
        pairs.Sort((a, b) => a.Cost != b.Cost ? a.Cost.CompareTo(b.Cost) : a.Track.Id.CompareTo(b.Track.Id));

        var usedTracks = new HashSet<int>();
        var usedDets = new bool[ctx.Detections.Count];
        foreach (var (_, track, det) in pairs)
        {
            if (usedDets[det] || usedTracks.Contains(track.Id)) continue;
            track.Update(ctx.Detections[det], ctx.Time);
            usedDets[det] = true;
            usedTracks.Add(track.Id);
        }

        for (int j = 0; j < ctx.Detections.Count; j++)
            if (!usedDets[j]) _tracks.Add(new KalmanTrack(_nextId++, ctx.Detections[j], ctx.Time, _set));

        foreach (KalmanTrack t in _tracks) t.EndFrame();
        _tracks.RemoveAll(t => t.FailedToConfirm || ctx.Time - t.LastSeenTime > _set.MaxCoastSeconds);
    }
}
