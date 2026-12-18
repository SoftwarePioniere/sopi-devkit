using System.Net.Http.Json;
using System.Text.Json;
using DevKit.Core.Configuration;
using Spectre.Console;

namespace DevKit.Cli;

/// <summary><c>devkit doctor</c> — dieselben Fragen wie die Ampel der Workbench, rein lesend.</summary>
public static class DoctorCommand
{
    private sealed record Probe(string Name, string Status, string Detail);

    public static async Task<int> RunAsync(string[] rest)
    {
        var config = CliCommon.LoadConfig(ref rest);
        var probes = new List<Probe>();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var api = config.Api.BaseUrl.TrimEnd('/');

        // api: Health-Endpoint, sonst Katalog-URL als Lebenszeichen
        probes.Add(await CheckAsync(http, "api", async () =>
        {
            var url = api + config.Api.HealthPath;
            using var response = await http.GetAsync(url);
            return (response.IsSuccessStatusCode ? "ok" : "warn", $"{url} → HTTP {(int)response.StatusCode}");
        }));

        if (config.Auth.Provider == "dev-endpoint" && config.Auth.UsersUrl is { Length: > 0 } usersUrl)
        {
            probes.Add(await CheckAsync(http, "auth", async () =>
            {
                using var response = await http.GetAsync(api + usersUrl);

                if (!response.IsSuccessStatusCode)
                    return ("fail", $"{api}{usersUrl} → HTTP {(int)response.StatusCode}");

                var json = await response.Content.ReadAsStringAsync();
                var count = JsonDocument.Parse(json).RootElement.GetArrayLength();
                return ("ok", $"{count} Benutzer im Katalog");
            }));
        }
        else
        {
            probes.Add(new Probe("auth", "off", $"provider {config.Auth.Provider}"));
        }

        probes.Add(await CheckAsync(http, "openapi", async () =>
        {
            using var response = await http.GetAsync(api + config.Api.OpenApi.IndexUrl);

            if (!response.IsSuccessStatusCode)
                return ("fail", $"{api}{config.Api.OpenApi.IndexUrl} → HTTP {(int)response.StatusCode}");

            var names = await response.Content.ReadFromJsonAsync<List<string>>() ?? [];
            var matched = names
                .Where(n => n.EndsWith(config.Api.OpenApi.Suffix, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();

            return (matched > 0 ? "ok" : "warn", $"{matched} × {config.Api.OpenApi.Suffix} von {names.Count} Dokumenten");
        }));

        if (config.Features.Mailpit is { } mailpit)
        {
            probes.Add(await CheckAsync(http, "mailpit", async () =>
            {
                using var response = await http.GetAsync(mailpit.Url.TrimEnd('/') + "/api/v1/messages?limit=1");
                return response.IsSuccessStatusCode
                    ? ("ok", mailpit.Url)
                    : ("warn", $"{mailpit.Url} → HTTP {(int)response.StatusCode}");
            }));
        }

        foreach (var (name, url) in config.Features.Links)
        {
            probes.Add(await CheckAsync(http, name, async () =>
            {
                using var response = await http.GetAsync(url);
                return response.IsSuccessStatusCode ? ("ok", url) : ("warn", $"{url} → HTTP {(int)response.StatusCode}");
            }));
        }

        var hostUrl = $"http://localhost:{config.Ports.Host}";
        probes.Add(await CheckAsync(http, "workbench", async () =>
        {
            try
            {
                using var response = await http.GetAsync($"{hostUrl}/api/health");
                return response.IsSuccessStatusCode ? ("ok", hostUrl) : ("warn", $"{hostUrl} → HTTP {(int)response.StatusCode}");
            }
            catch (Exception)
            {
                return ("off", $"{hostUrl} läuft nicht (devkit serve)");
            }
        }));

        var table = new Table().AddColumn("check").AddColumn("status").AddColumn("detail");
        foreach (var probe in probes)
        {
            var colored = probe.Status switch
            {
                "ok" => "[green]ok[/]",
                "warn" => "[yellow]warn[/]",
                "off" => "[grey]off[/]",
                _ => "[red]fail[/]",
            };
            table.AddRow(probe.Name, colored, probe.Detail);
        }

        AnsiConsole.Write(table);
        return probes.Any(p => p.Status == "fail") ? 1 : 0;
    }

    private static async Task<Probe> CheckAsync(HttpClient http, string name, Func<Task<(string, string)>> check)
    {
        try
        {
            var (status, detail) = await check();
            return new Probe(name, status, detail);
        }
        catch (Exception ex)
        {
            return new Probe(name, ex is HttpRequestException or TaskCanceledException ? "fail" : "fail", ex.Message);
        }
    }
}
