using System.Globalization;
using System.Text;
using HeatController.Model;

namespace HeatController.Io;

/// <summary>Writes commands.csv with the exact required header, using invariant culture.</summary>
public sealed class CsvCommandWriter : IDisposable
{
    public const string Header =
        "scenario_id,frame_id,timestamp_s,controller_state,selected_track_id,command_valid," +
        "command_velocity_x_body_mps,command_velocity_y_body_mps,command_angular_velocity_z_radps," +
        "drivetrain_brake,command_launcher_yaw_rad,command_launcher_pitch_rad," +
        "command_projectile_speed_mps,command_fire,cancel_fire";

    private readonly StreamWriter _writer;

    public CsvCommandWriter(string path)
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _writer = new StreamWriter(path, false, new UTF8Encoding(false)) { NewLine = "\n" };
        _writer.WriteLine(Header);
    }

    public void Write(string scenarioId, string frameId, string timestamp, Command c)
    {
        var sb = new StringBuilder(160);
        sb.Append(Escape(scenarioId)).Append(',')
          .Append(frameId).Append(',')
          .Append(timestamp).Append(',')
          .Append(c.State.ToString()).Append(',')
          .Append(c.SelectedTrackId.ToString(CultureInfo.InvariantCulture)).Append(',')
          .Append(c.CommandValid ? '1' : '0').Append(',')
          .Append(F(c.Vx)).Append(',')
          .Append(F(c.Vy)).Append(',')
          .Append(F(c.Omega)).Append(',')
          .Append(c.Brake ? '1' : '0').Append(',')
          .Append(F(c.LauncherYaw)).Append(',')
          .Append(F(c.LauncherPitch)).Append(',')
          .Append(F(c.ProjectileSpeed)).Append(',')
          .Append(c.Fire ? '1' : '0').Append(',')
          .Append(c.CancelFire ? '1' : '0');
        _writer.WriteLine(sb.ToString());
    }

    public void Dispose() => _writer.Dispose();

    /// <summary>Round-trippable invariant formatting; non-finite values become 0.</summary>
    private static string F(double v) => (double.IsFinite(v) ? v : 0.0).ToString("R", CultureInfo.InvariantCulture);

    private static string Escape(string s)
        => s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
}
