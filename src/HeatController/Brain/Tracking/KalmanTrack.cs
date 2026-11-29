using HeatController.Config;

namespace HeatController.Brain.Tracking;

/// <summary>
/// One tracked target. World X and Y each use an independent constant-velocity Kalman filter
/// with state [position, velocity]; the detector's velocity estimate is used as a second
/// measurement. Height (Z) is low-pass filtered. The track also remembers the latest external
/// track ID it was matched to and votes on armor IDs so one misclassified frame cannot change
/// its identity.
/// </summary>
public sealed class KalmanTrack
{
    private readonly ControllerSettings _set;
    private readonly Axis _x, _y;
    private readonly Dictionary<long, int> _armorVotes = new();
    private readonly Queue<bool> _recentHits = new();

    public int Id { get; }
    public long ExternalTrackId { get; private set; } = -1;
    public double Z { get; private set; } = 0.5;
    public double LastSeenTime { get; private set; }
    public double LastMeasAgeMs { get; private set; }
    public double Confidence { get; private set; }
    public bool ObservedThisFrame { get; private set; }
    public bool Confirmed { get; private set; }
    public int Hits { get; private set; }
    public int FramesAlive { get; private set; }
    /// <summary>Normalised innovation of the last update (large = measurement disagreed with prediction).</summary>
    public double LastInnovation { get; private set; }

    public double X => _x.P;
    public double Y => _y.P;
    public double Vx => _x.V;
    public double Vy => _y.V;
    public double Speed => Math.Sqrt(Vx * Vx + Vy * Vy);
    /// <summary>1-sigma position uncertainty (m), averaged over both axes.</summary>
    public double PositionSigma => Math.Sqrt(0.5 * (_x.Ppp + _y.Ppp));

    public long? VotedArmorId
    {
        get
        {
            long? best = null;
            int bestCount = 0;
            foreach (var (armor, count) in _armorVotes)
                if (count > bestCount || (count == bestCount && armor < best)) { best = armor; bestCount = count; }
            return best;
        }
    }

    public KalmanTrack(int id, CleanDetection d, double time, ControllerSettings settings)
    {
        _set = settings;
        Id = id;
        double pv = d.Vx.HasValue ? settings.MeasVelSigma : 1.0;
        _x = new Axis(d.X, d.Vx ?? 0, settings.MeasPosSigma, pv);
        _y = new Axis(d.Y, d.Vy ?? 0, settings.MeasPosSigma, pv);
        if (d.Z is double z) Z = z;
        Absorb(d, time);
        Hits = 1;
    }

    /// <summary>Advance the filter by <paramref name="dt"/> seconds and clear the per-frame flag.</summary>
    public void Predict(double dt)
    {
        ObservedThisFrame = false;
        FramesAlive++;
        if (dt > 0)
        {
            _x.Predict(dt, _set.ProcessAccelSigma);
            _y.Predict(dt, _set.ProcessAccelSigma);
        }
    }

    /// <summary>Fuse a matched detection.</summary>
    public void Update(CleanDetection d, double time)
    {
        double ix = _x.Update(d.X, d.Vx, _set.MeasPosSigma, _set.MeasVelSigma);
        double iy = _y.Update(d.Y, d.Vy, _set.MeasPosSigma, _set.MeasVelSigma);
        LastInnovation = Math.Sqrt(ix * ix + iy * iy);
        if (d.Z is double z) Z += _set.ZSmoothing * (z - Z);
        Hits++;
        Absorb(d, time);
    }

    /// <summary>Record whether this frame produced a hit and update the confirmed flag.</summary>
    public void EndFrame()
    {
        _recentHits.Enqueue(ObservedThisFrame);
        while (_recentHits.Count > Math.Max(1, _set.ConfirmWindowFrames)) _recentHits.Dequeue();
        if (!Confirmed && _recentHits.Count(h => h) >= _set.ConfirmHits) Confirmed = true;
    }

    /// <summary>True when a tentative track has had its chance to confirm and failed.</summary>
    public bool FailedToConfirm => !Confirmed && FramesAlive >= _set.ConfirmWindowFrames;

    /// <summary>Predicted position <paramref name="ahead"/> seconds after the current filter time.</summary>
    public (double X, double Y) PredictPosition(double ahead) => (X + Vx * ahead, Y + Vy * ahead);

    private void Absorb(CleanDetection d, double time)
    {
        ObservedThisFrame = true;
        LastSeenTime = time;
        LastMeasAgeMs = d.AgeMs;
        Confidence = Hits <= 1 ? d.Confidence : 0.8 * Confidence + 0.2 * d.Confidence;
        if (d.TrackId is long tid) ExternalTrackId = tid;
        if (d.ArmorId is long armor) _armorVotes[armor] = _armorVotes.GetValueOrDefault(armor) + 1;
    }

    /// <summary>Two-state [position, velocity] Kalman filter for one axis.</summary>
    private sealed class Axis
    {
        public double P, V;                 // state
        public double Ppp, Ppv, Pvv;        // symmetric covariance

        public Axis(double p, double v, double sigmaP, double sigmaV)
        {
            P = p; V = v;
            Ppp = sigmaP * sigmaP; Ppv = 0; Pvv = sigmaV * sigmaV;
        }

        public void Predict(double dt, double accelSigma)
        {
            P += V * dt;
            double q = accelSigma * accelSigma;
            double dt2 = dt * dt;
            double npp = Ppp + 2 * dt * Ppv + dt2 * Pvv + q * dt2 * dt2 / 4;
            double npv = Ppv + dt * Pvv + q * dt2 * dt / 2;
            double nvv = Pvv + q * dt2;
            Ppp = npp; Ppv = npv; Pvv = nvv;
        }

        /// <summary>Update with a position (and optional velocity) measurement; returns normalised position innovation.</summary>
        public double Update(double zp, double? zv, double rp, double rv)
        {
            double rpp = rp * rp;
            double yp = zp - P;
            double innovation = yp / Math.Sqrt(Ppp + rpp);
            if (zv is double v)
            {
                // Full 2x2 update, H = I, R = diag(rp^2, rv^2).
                double yv = v - V;
                double s11 = Ppp + rpp, s12 = Ppv, s22 = Pvv + rv * rv;
                double det = s11 * s22 - s12 * s12;
                if (det <= 1e-12) return innovation;
                double i11 = s22 / det, i12 = -s12 / det, i22 = s11 / det;
                // K = P * S^-1
                double k11 = Ppp * i11 + Ppv * i12, k12 = Ppp * i12 + Ppv * i22;
                double k21 = Ppv * i11 + Pvv * i12, k22 = Ppv * i12 + Pvv * i22;
                P += k11 * yp + k12 * yv;
                V += k21 * yp + k22 * yv;
                // P = (I - K) P
                double npp = (1 - k11) * Ppp - k12 * Ppv;
                double npv = (1 - k11) * Ppv - k12 * Pvv;
                double nvv = -k21 * Ppv + (1 - k22) * Pvv;
                Ppp = npp; Ppv = npv; Pvv = nvv;
            }
            else
            {
                double s = Ppp + rpp;
                double k1 = Ppp / s, k2 = Ppv / s;
                P += k1 * yp;
                V += k2 * yp;
                double npp = (1 - k1) * Ppp;
                double npv = (1 - k1) * Ppv;
                double nvv = Pvv - k2 * Ppv;
                Ppp = npp; Ppv = npv; Pvv = nvv;
            }
            return innovation;
        }
    }
}
