namespace DevKit.Core.Configuration;

/// <summary>
/// Löst relative Pfade aus der Konfiguration auf. Basis ist das Arbeitsverzeichnis
/// (bei <c>dotnet run</c> das Projektverzeichnis), nicht <c>bin/…</c> — sonst landen
/// Cache und Zustand zwischen Build-Artefakten.
/// </summary>
public static class DevKitPaths
{
    public static string Resolve(string? configured, string fallback)
    {
        var value = string.IsNullOrWhiteSpace(configured) ? fallback : configured;

        return Path.IsPathRooted(value)
            ? value
            : Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), value));
    }
}
