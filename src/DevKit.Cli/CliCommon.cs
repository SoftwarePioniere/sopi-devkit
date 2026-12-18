using DevKit.Core.Configuration;

namespace DevKit.Cli;

/// <summary>Bricht den Befehl mit bereits ausgegebener Meldung ab (Exit 2).</summary>
public sealed class CliAbortException : Exception
{
    public CliAbortException() : base("abgebrochen")
    {
    }
}

/// <summary>Gemeinsame Argumente und Config-Auflösung für alle Befehle.</summary>
public static class CliCommon
{
    /// <summary>Konsumiert <c>-c|--config &lt;pfad&gt;</c> und <c>--yes</c>/<c>--json</c> aus der Arg-Liste.</summary>
    public static DevKitConfig LoadConfig(ref string[] rest)
    {
        var startDirectory = (string?)null;

        for (var i = 0; i < rest.Length; i++)
        {
            if (rest[i] is "-c" or "--config" && i + 1 < rest.Length)
            {
                startDirectory = rest[i + 1];
                rest = rest[..i].Concat(rest[(i + 2)..]).ToArray();
                break;
            }
        }

        var path = startDirectory is not null
            ? Directory.Exists(startDirectory)
                ? Path.Combine(startDirectory, DevKitConfig.FileName)
                : startDirectory
            : ConfigLoader.FindConfigFile(null);

        if (!File.Exists(path))
            throw new FileNotFoundException($"Kein {DevKitConfig.FileName} gefunden: {path}");

        var config = ConfigLoader.LoadFile(path);
        var issues = ConfigLoader.Validate(config);

        foreach (var issue in issues.Where(i => i.Severity == ConfigSeverity.Warning))
            Console.Error.WriteLine($"warn  [{issue.Code}] {issue.Path}: {issue.Message}");

        var errors = issues.Where(i => i.Severity == ConfigSeverity.Error).ToList();

        if (errors.Count > 0)
        {
            foreach (var issue in errors)
                Console.Error.WriteLine($"fehler[{issue.Code}] {issue.Path}: {issue.Message}");

            throw new CliAbortException();
        }

        return config;
    }

    public static bool HasFlag(string[] rest, string flag) => Array.IndexOf(rest, flag) >= 0;

    public static string[] Without(string[] rest, params string[] flags) =>
        rest.Where(a => !flags.Contains(a)).ToArray();

    /// <summary>Der Pfad-Wert von -c/--config (falls gesetzt) — für die Bereinigung von Namen.</summary>
    public static string? ConfigValueOf(string[] rest)
    {
        var index = Array.FindIndex(rest, a => a is "-c" or "--config");
        return index >= 0 && index + 1 < rest.Length ? rest[index + 1] : null;
    }
}
