using System.Globalization;
using HeatController.Brain;
using HeatController.Config;
using HeatController.Io;
using HeatController.Model;

namespace HeatController;

/// <summary>
/// Entry point.
/// Usage: HeatController observations.csv commands.csv interface_config.json [controller_settings.json] [--sample-port]
/// controller_settings.json is optional; when not given, one next to the executable is used if present.
/// --sample-port runs an exact C# port of the organizers' sample controller (used to verify our I/O).
/// Writes exactly one command row per observation row and always exits 0 once the output file
/// could be opened; a failure inside one frame produces a safe fallback row for that frame.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        bool samplePort = args.Contains("--sample-port");
        args = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
        if (args.Length < 3)
        {
            Console.Error.WriteLine("Usage: HeatController <observations.csv> <commands.csv> <interface_config.json> [controller_settings.json]");
            return 2;
        }

        string obsPath = args[0], cmdPath = args[1], cfgPath = args[2];
        InterfaceConfig cfg;
        try
        {
            cfg = InterfaceConfig.Load(cfgPath);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Warning: could not read {cfgPath} ({ex.Message}); using published defaults.");
            cfg = new InterfaceConfig();
        }

        ControllerSettings settings;
        string settingsPath = args.Length > 3 ? args[3] : Path.Combine(AppContext.BaseDirectory, "controller_settings.json");
        try
        {
            settings = ControllerSettings.LoadOrDefault(settingsPath);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Warning: could not read {settingsPath} ({ex.Message}); using default settings.");
            settings = new ControllerSettings();
        }

        try
        {
            using var reader = new CsvObservationReader(obsPath, cfg.MaxTargets);
            using var writer = new CsvCommandWriter(cmdPath);
            Func<Observation, Command> step = samplePort
                ? new SamplePortController(cfg).Step
                : new Controller(cfg, settings).Step;
            var ids = new RowIdentity(cfg.NominalDt);

            Observation? obs;
            while ((obs = reader.ReadNext()) != null)
            {
                Command cmd;
                try
                {
                    cmd = step(obs);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Frame {obs.FrameIdRaw}: {ex.GetType().Name}: {ex.Message}");
                    cmd = SafeFallback(cfg);
                }
                var (frame, time) = ids.Next(obs);
                writer.Write(obs.ScenarioId, frame, time, cmd);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Fatal: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
        return 0;
    }

    /// <summary>Command used when a frame throws: stop, brake, never fire.</summary>
    private static Command SafeFallback(InterfaceConfig cfg) => new()
    {
        State = ControllerState.FAULT,
        Brake = true,
        CancelFire = true,
        LauncherYaw = 0,
        LauncherPitch = Math.Clamp(0.0, cfg.Launcher.PitchMinRad, cfg.Launcher.PitchMaxRad),
        ProjectileSpeed = Math.Clamp(cfg.Launcher.DefaultProjectileSpeedMps,
            cfg.Launcher.ProjectileSpeedMinMps, cfg.Launcher.ProjectileSpeedMaxMps),
    };

    /// <summary>
    /// Echoes frame_id and timestamp_s exactly as given when they are valid, and synthesises
    /// monotonic values when a cell is missing or garbage (so the output always validates).
    /// </summary>
    private sealed class RowIdentity
    {
        private readonly double _nominalDt;
        private long _lastFrame = -1;
        private double _lastTime = double.NaN;

        public RowIdentity(double nominalDt) => _nominalDt = nominalDt;

        public (string Frame, string Time) Next(Observation o)
        {
            string frame;
            if (o.FrameId is long f) { frame = o.FrameIdRaw; _lastFrame = f; }
            else { _lastFrame++; frame = _lastFrame.ToString(CultureInfo.InvariantCulture); }

            string time;
            if (o.TimestampS is double t && (double.IsNaN(_lastTime) || t >= _lastTime))
            {
                time = o.TimestampRaw;
                _lastTime = t;
            }
            else
            {
                _lastTime = double.IsNaN(_lastTime) ? 0.0 : _lastTime + (o.DtS is > 0 ? o.DtS.Value : _nominalDt);
                time = _lastTime.ToString("R", CultureInfo.InvariantCulture);
            }
            return (frame, time);
        }
    }
}
