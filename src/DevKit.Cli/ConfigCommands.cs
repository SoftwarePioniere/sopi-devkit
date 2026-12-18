using System.Text.Json;
using DevKit.Core.Configuration;

namespace DevKit.Cli;

/// <summary><c>devkit config validate|show</c> — Contract-Check für Config-Repos (ADR 0002).</summary>
public static class ConfigCommands
{
    public static async Task<int> RunAsync(string[] rest)
    {
        var sub = rest.Length > 0 ? rest[0].ToLowerInvariant() : "validate";
        var tail = rest.Length > 0 ? rest[1..] : rest;
        var json = CliCommon.HasFlag(tail, "--json");

        var config = CliCommon.LoadConfig(ref tail);

        switch (sub)
        {
            case "validate":
                return Validate(config, json);
            case "show":
                Console.WriteLine(JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
                return 0;
            default:
                Console.Error.WriteLine($"config kennt nur validate und show, nicht '{sub}'.");
                return 2;
        }
    }

    private static int Validate(DevKitConfig config, bool json)
    {
        var issues = ConfigLoader.Validate(config);
        var errors = issues.Where(i => i.Severity == ConfigSeverity.Error).ToList();

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                file = config.ConfigPath,
                valid = errors.Count == 0,
                issues = issues.Select(i => new { severity = i.Severity.ToString().ToLowerInvariant(), code = i.Code, path = i.Path, message = i.Message }),
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            Console.WriteLine($"Datei:   {config.ConfigPath}");
            Console.WriteLine($"Projekt: {config.Project.Name} (Compose: {config.Project.ComposeProject})");

            foreach (var issue in issues)
                Console.WriteLine($"{issue.Severity.ToString().ToLowerInvariant(),7} [{issue.Code}] {issue.Path}: {issue.Message}");

            Console.WriteLine(issues.Count == 0
                ? "ok — keine Befunde."
                : $"{errors.Count} Fehler, {issues.Count - errors.Count} Warnungen.");
        }

        return errors.Count == 0 ? 0 : 1;
    }
}
