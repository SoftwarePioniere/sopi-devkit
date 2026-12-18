using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DevKit.Core.Configuration;

namespace DevKit.Core.Scenarios;

/// <summary>
/// Letzte Mandantenwahl eines Szenarios (ADR 0018). Genau eines von <see cref="Mandant"/> und
/// <see cref="NewMandantId"/> ist gesetzt; das leere Feld entfällt im JSON.
/// </summary>
public sealed record ScenarioDefault(
    string Mode,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mandant = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NewMandantId = null);

/// <summary>
/// Merkt sich pro Szenario die zuletzt gestartete Mandantenwahl in
/// <c>.data/scenario-defaults.json</c> — Host-State, nicht Browser (ADR 0018). Fehlt die Datei oder
/// ist sie kaputt, gilt ein leerer Zustand; der Host bleibt bedienbar.
/// </summary>
public sealed class ScenarioDefaults(IOptions<DevKitOptions> options, ILogger<ScenarioDefaults> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented               = true,
        PropertyNamingPolicy        = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly Lock _sync = new();

    private string DefaultsFile => DevKitPaths.Resolve(options.Value.ScenarioDefaultsFile, ".data/scenario-defaults.json");

    /// <summary>Die letzte Wahl des Szenarios oder <c>null</c>, wenn nichts gespeichert ist.</summary>
    public ScenarioDefault? Get(string scenarioId)
    {
        lock (_sync)
        {
            var all = Load();

            return all.TryGetValue(scenarioId, out var value) ? value : null;
        }
    }

    /// <summary>Überschreibt die Wahl des Szenarios; <c>mode: new</c> merkt die angelegte Id.</summary>
    public void Remember(string scenarioId, string mode, string mandant)
    {
        lock (_sync)
        {
            var all = Load();

            all[scenarioId] = mode == "new"
                ? new ScenarioDefault("new", NewMandantId: mandant)
                : new ScenarioDefault("existing", Mandant: mandant);

            Save(all);
        }
    }

    /// <summary>
    /// Liest die Datei bei jedem Zugriff neu — so gelten externe Änderungen und ein kaputtes JSON
    /// führt sofort zu leerem Zustand statt zu einem veralteten Cache.
    /// </summary>
    private Dictionary<string, ScenarioDefault> Load()
    {
        try
        {
            if (!File.Exists(DefaultsFile))
                return new(StringComparer.OrdinalIgnoreCase);

            var json = File.ReadAllText(DefaultsFile);
            var map  = JsonSerializer.Deserialize<Dictionary<string, ScenarioDefault>>(json, JsonOptions);

            return map is null
                ? new Dictionary<string, ScenarioDefault>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, ScenarioDefault>(map, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Szenario-Defaults nicht lesbar ({File}): {Message}", DefaultsFile, ex.Message);
            return new Dictionary<string, ScenarioDefault>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private void Save(Dictionary<string, ScenarioDefault> all)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DefaultsFile)!);
            File.WriteAllText(DefaultsFile, JsonSerializer.Serialize(all, JsonOptions));
        }
        catch (Exception ex)
        {
            logger.LogWarning("Szenario-Defaults nicht schreibbar ({File}): {Message}", DefaultsFile, ex.Message);
        }
    }
}
