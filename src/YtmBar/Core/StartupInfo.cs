using System.Reflection;

namespace YtmBar.Core;

/// <summary>Что писать в журнал при запуске: какая сборка, на какой Windows и как её запустили.</summary>
public static class StartupInfo
{
    /// <summary>«YTM Bar 1.0.0 (99d4e0e), Windows 10.0.26300, установленная, --tray».</summary>
    public static string Describe(IEnumerable<string> args) =>
        Format(Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            Environment.OSVersion.Version, AppPaths.IsPortable, args);

    public static string Format(string? version, Version windows, bool portable, IEnumerable<string> args)
    {
        // «1.0.0+99d4e0e5…» → «1.0.0 (99d4e0e)»: по хэшу коммита видно, какая сборка писала журнал.
        var parts = (version ?? "?").Split('+', 2);
        var build = parts.Length == 2 ? $"{parts[0]} ({parts[1][..Math.Min(7, parts[1].Length)]})" : parts[0];
        var launch = string.Join(" ", args);
        return $"YTM Bar {build}, Windows {windows}, {(portable ? "portable" : "установленная")}"
            + (launch.Length > 0 ? $", {launch}" : "");
    }
}
