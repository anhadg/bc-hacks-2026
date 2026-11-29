using HeatController.Brain;
using HeatController.Brain.Tracking;
using HeatController.Config;
using HeatController.Io;
using HeatController.Util;
using Xunit;

namespace HeatController.Tests;

public class PipelineTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(Math.PI + 0.1, -Math.PI + 0.1)]
    [InlineData(-Math.PI - 0.1, Math.PI - 0.1)]
    [InlineData(7 * Math.PI, -Math.PI)]
    public void Wrap_MapsIntoMinusPiToPi(double input, double expected)
        => Assert.Equal(expected, MathUtil.Wrap(input), 9);

    [Fact]
    public void SplitLine_HandlesQuotes()
        => Assert.Equal(new[] { "a", "b,c", "d\"e", "" }, CsvObservationReader.SplitLine("a,\"b,c\",\"d\"\"e\","));

    [Fact]
    public void Reader_TurnsGarbageIntoNulls()
    {
        string path = Path.GetTempFileName();
        File.WriteAllText(path,
            "scenario_id,frame_id,timestamp_s,robot_x_world_m,target_0_valid,target_0_x_world_m,target_0_y_world_m\n" +
            "s,0,0.0,abc,1,NaN,2\n" +
            "s,1,,1e999,,,\n");
        using (var r = new CsvObservationReader(path, 4))
        {
            var a = r.ReadNext()!;
            Assert.Null(a.RobotX);
            Assert.Single(a.Detections);
            Assert.Null(a.Detections[0].X);
            var b = r.ReadNext()!;
            Assert.Null(b.TimestampS);
            Assert.Null(b.RobotX);
            Assert.Empty(b.Detections);
            Assert.Null(r.ReadNext());
        }
        File.Delete(path);
    }

    [Fact]
    public void Kalman_ConvergesOnNoisyConstantVelocityTarget()
    {
        var set = new ControllerSettings();
        var rng = new Random(7);
        double Noise() => 0.11 * Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
        double x = 5, y = 1, vx = 0.3, vy = -0.4;
        KalmanTrack? track = null;
        double sumErr = 0;
        int n = 0;
        for (int k = 0; k < 300; k++)
        {
            double t = k * 0.05;
            x += vx * 0.05; y += vy * 0.05;
            var det = new CleanDetection(100, 1, x + Noise(), y + Noise(), 0.5, vx + Noise(), vy + Noise(), 0.7, 0);
            if (track == null) track = new KalmanTrack(1, det, t, set);
            else { track.Predict(0.05); track.Update(det, t); }
            if (k > 100) { sumErr += Math.Sqrt((track.X - x) * (track.X - x) + (track.Y - y) * (track.Y - y)); n++; }
        }
        Assert.True(sumErr / n < 0.06, $"mean filtered error {sumErr / n:F3} m should beat raw noise 0.11 m");
    }

    [Fact]
    public void TrackManager_KeepsIdentityWhenTrackIdChanges()
    {
        var set = new ControllerSettings();
        var tm = new TrackManager(set);
        for (int k = 0; k < 40; k++)
        {
            long externalId = k < 20 ? 100 : 555; // tracker renumbers mid-way
            var ctx = new FrameContext
            {
                Time = k * 0.05, Dt = 0.05,
                Detections = new[] { new CleanDetection(externalId, 1, 5 + 0.01 * k, 1, 0.5, 0.2, 0, 0.8, 0) },
            };
            tm.Update(ctx);
        }
        Assert.Single(tm.Tracks);
        Assert.Equal(555, tm.Tracks[0].ExternalTrackId);
        Assert.Equal(1L, tm.Tracks[0].VotedArmorId);
    }

    [Fact]
    public void FireController_NeverFiresAtTentativeTrack()
    {
        var cfg = new InterfaceConfig();
        var set = new ControllerSettings { ConfirmHits = 2 };
        var det = new CleanDetection(100, 1, 4, 0, 0.5, 0, 0, 0.9, 0);
        var track = new KalmanTrack(1, det, 0, set); // one hit: tentative
        var ctx = new FrameContext
        {
            Time = 5, Dt = 0.05, MatchTimeRemaining = 25, LauncherYaw = 0, LauncherPitch = 0.12,
            Safety = new SafetyFlags(false, true, true, true, true, true, false, false, false, false),
        };
        var aim = new AimSolution(0, 0.12, 4, 0.001, false);
        Assert.False(track.Confirmed);
        Assert.Equal(FireReason.StaleTarget, new FireController(cfg, set).Decide(track, aim, ctx, 0, 0.12));
    }
}
