using System.Linq;
using System.Reflection;

namespace ViaVerba;

/// <summary>Verzia a datum zostavenia z vlastnosti programu (Directory.Build.props).</summary>
public static class AppVersion
{
    private static readonly Assembly Asm = typeof(AppVersion).Assembly;
    public static string Version => (Asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+')[0];
    public static string BuildDate => Asm.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "BuildDate")?.Value ?? "";
    /// <summary>Verzia na zobrazenie: "0.8.0-AI" ako "0.8.0 AI".</summary>
    public static string Pretty => Version.Replace("-", " ");
    public static string Display => $"Via.Verba v{Pretty}" + (BuildDate.Length > 0 ? $" · zostavené {BuildDate}" : "");
}
