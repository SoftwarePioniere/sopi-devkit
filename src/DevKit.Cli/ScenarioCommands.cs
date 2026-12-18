using System.Text.Json;
using DevKit.Core.Configuration;
using Spectre.Console;

namespace DevKit.Cli;

/// <summary>
/// <c>devkit scenarios</c>: Liste direkt aus den YAML-Dateien des Config-Repos,
/// <c>run</c> über den laufenden Host — die Timeline bleibt Sache der Workbench (ADR 0003).
/// </summary>
public static class ScenarioCommands
{
    public static async Task<int> RunAsync(string[] rest)
    {
        var config = CliCommon.LoadConfig(ref rest);
        var sub = rest.Length > 0 ? rest[0].ToLowerInvariant() : "list";

        return sub switch
        {
            "list" => List(config),
            "run" => rest.Length > 1 ? await RunScenarioAsync(config, rest[1]) : Need("run <id>"),
            _ => Need("list | run <id>"),
        };
    }

    private static int List(DevKitConfig config)
    {
        var root = config.Resolve(config.Scenarios.Path);

        if (!Directory.Exists(root))
        {
            Console.Error.WriteLine($"Szenario-Verzeichnis fehlt: {root}");
            return 2;
        }

        var table = new Table().AddColumn("szenario").AddColumn("datei");

        foreach (var file in Directory.EnumerateFiles(root, "*.yaml", SearchOption.AllDirectories).Order())
        {
            var relative = Path.GetRelativePath(root, file);
            var id = relative.Replace('\\', '.').Replace('/', '.');
            id = id[..^Path.GetExtension(id).Length];
            table.AddRow(id, relative);
        }

        AnsiConsole.Write(table);
        return 0;
    }

    internal static async Task<int> RunScenarioAsync(DevKitConfig config, string scenarioId)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var host = $"http://localhost:{config.Ports.Host}";

        JsonElement start;
        try
        {
            var response = await http.PostAsync($"{host}/api/runs",
                new StringContent(JsonSerializer.Serialize(new { scenario = scenarioId }), System.Text.Encoding.UTF8, "application/json"));

            if (!response.IsSuccessStatusCode)
            {
                Console.Error.WriteLine($"Start fehlgeschlagen (HTTP {(int)response.StatusCode}): {await response.Content.ReadAsStringAsync()}");
                return 1;
            }

            start = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        }
        catch (HttpRequestException)
        {
            Console.Error.WriteLine($"Host läuft nicht — erst devkit serve, dann devkit scenarios run {scenarioId}.");
            return 2;
        }

        var runId = start.GetProperty("id").ToString();
        var status = "running";

        AnsiConsole.Status().Start($"Lauf {runId} …", ctx =>
        {
            while (true)
            {
                Thread.Sleep(1000);
                var json = http.GetStringAsync($"{host}/api/runs/{runId}").GetAwaiter().GetResult();
                status = JsonDocument.Parse(json).RootElement.GetProperty("status").ToString();

                if (status != "running")
                    break;

                ctx.Status($"Lauf {runId}: {status}");
            }
        });

        Console.WriteLine(status == "ok"
            ? $"ok  — Lauf {runId} (Details und Artefakte: {host})"
            : $"{status} — Lauf {runId} (Fehlerschritte in der Workbench-Timeline)");

        return status == "ok" ? 0 : 1;
    }

    private static int Need(string expected)
    {
        Console.Error.WriteLine($"erwartet: devkit scenarios {expected}");
        return 2;
    }
}
