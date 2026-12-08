using JetBrains.Annotations;

namespace KSP.Retooled.Launcher.Common;

[PublicAPI]
public static class MathUtils
{
    public static bool Approximately(double a, double b, double tolerance = 1E-9) => Math.Abs(a - b) <= tolerance;
}
