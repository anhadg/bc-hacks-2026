namespace HeatController.Util;

public static class MathUtil
{
    /// <summary>Wrap an angle into [-pi, pi).</summary>
    public static double Wrap(double angle)
    {
        double a = (angle + Math.PI) % (2 * Math.PI);
        if (a < 0) a += 2 * Math.PI;
        return a - Math.PI;
    }

    public static double Clamp(double value, double lo, double hi) => Math.Max(lo, Math.Min(hi, value));

    /// <summary>Clamp, also mapping NaN to the fallback value.</summary>
    public static double SafeClamp(double value, double lo, double hi, double fallback = 0.0)
        => double.IsFinite(value) ? Clamp(value, lo, hi) : Clamp(fallback, lo, hi);

    public static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);

    /// <summary>Move <paramref name="current"/> toward <paramref name="target"/> by at most <paramref name="maxStep"/>.</summary>
    public static double StepToward(double current, double target, double maxStep)
        => current + Clamp(target - current, -maxStep, maxStep);
}
