using System.Text.Json;
using System.Text.Json.Nodes;

namespace DevKit.Core.Scenarios;

/// <summary>
/// Löst Datenpfade für Szenarien auf (ADR 0028). Zuerst relativ zu <c>scenarios/</c>, danach relativ
/// zum Repo-Root. Absolute Pfade und <c>..</c> sind Fehler.
/// </summary>
public static class ScenarioDataResolver
{
    /// <summary>Liest und parst eine JSON-Datei. Fehler nennen den deklarierten Pfad.</summary>
    public static JsonNode? Load(string path, string scenariosDirectory, string repositoryRoot)
    {
        var resolved = Resolve(path, scenariosDirectory, repositoryRoot);

        try
        {
            return JsonNode.Parse(File.ReadAllText(resolved));
        }
        catch (JsonException ex)
        {
            throw new DevKitException($"Daten sind kein gültiges JSON: {path} ({ex.Message})", 400);
        }
        catch (IOException ex)
        {
            throw new DevKitException($"Daten nicht lesbar: {path} ({ex.Message})", 400);
        }
    }

    /// <summary>Absoluter Pfad einer Datenquelle; wirft bei fehlender Datei oder unzulässigem Pfad.</summary>
    public static string Resolve(string path, string scenariosDirectory, string repositoryRoot)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new DevKitException("Datenpfad ist leer.", 400);

        if (Path.IsPathRooted(path))
            throw new DevKitException($"Datenpfad muss relativ sein: {path}", 400);

        if (path.Split('/', '\\').Any(segment => segment == ".."))
            throw new DevKitException($"Datenpfad darf kein '..' enthalten: {path}", 400);

        var candidates = new[]
        {
            Path.Combine(scenariosDirectory, path),
            Path.Combine(repositoryRoot, path)
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        var shown = Path.GetRelativePath(repositoryRoot, candidates[0]).Replace('\\', '/');
        throw new DevKitException(
            $"Datenpfad nicht gefunden: {shown} (auch nicht im Repo-Root).", 400);
    }
}
