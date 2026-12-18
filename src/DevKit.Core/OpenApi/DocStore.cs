using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DevKit.Core.Configuration;

namespace DevKit.Core.OpenApi;

/// <summary>Ein vom Devkit nutzbares Dokument (<c>-v2</c>), so wie es der Katalog meldet.</summary>
/// <param name="Name">Voller Name, z. B. <c>veranstaltungen-v2</c>.</param>
/// <param name="Short">Name ohne Suffix, z. B. <c>veranstaltungen</c>.</param>
/// <param name="Cached">Liegt das Dokument lokal auf Platte (offline nutzbar)?</param>
/// <param name="Reachable">Kam die Liste von der API (statt aus dem Cache)?</param>
public sealed record OpenApiDocInfo(string Name, string Short, bool Cached, bool Reachable);

/// <summary>
/// Lädt die <c>-v2</c>-Dokumente von der API und hält sie im Speicher und auf Platte.
/// Der Platten-Cache (ADR 0005) macht die Workbench auch dann benutzbar, wenn die API gerade neu startet.
/// </summary>
public sealed class DocStore(
    IHttpClientFactory httpClientFactory,
    IOptions<DevKitOptions> options,
    ILogger<DocStore> logger)
{
    public const string ClientName = "devkit-api";

    private readonly ConcurrentDictionary<string, string> _memory = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);

    private string ApiUrl => options.Value.ApiUrl.TrimEnd('/');

    private string CacheDir => DevKitPaths.Resolve(options.Value.CacheDir, ".data/openapi-cache");

    private string CacheFile(string doc) => Path.Combine(CacheDir, DocName.ToV2(doc, options.Value.OpenApiSuffix) + ".json");

    /// <summary>Doc-URL aus Muster; <c>{name}</c> ist der volle Dokumentname.</summary>
    private string DocPath(string name) =>
        options.Value.OpenApiDocUrl.Replace("{name}", Uri.EscapeDataString(name), StringComparison.Ordinal);

    private System.Text.RegularExpressions.Regex? DocFilter()
    {
        var pattern = options.Value.OpenApiFilter;
        if (string.IsNullOrWhiteSpace(pattern))
            return null;

        try
        {
            return new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        }
        catch (ArgumentException)
        {
            logger.LogWarning("api.openApi.filter ist kein gültiges Regex: {Pattern}", pattern);
            return null;
        }
    }

    /// <summary>Alle dem Devkit bekannten Dokumente (dedupliziert, nur <c>-v2</c>).</summary>
    public async Task<IReadOnlyList<OpenApiDocInfo>> ListAsync(CancellationToken cancellationToken = default)
    {
        var names     = new List<string>();
        var reachable = true;

        try
        {
            using var client = httpClientFactory.CreateClient(ClientName);
            var json = await client.GetStringAsync($"{ApiUrl}{options.Value.OpenApiIndexUrl}", cancellationToken);
            var suffix = options.Value.OpenApiSuffix;
            var filter = DocFilter();

            if (JsonNode.Parse(json) is JsonArray array)
            {
                names.AddRange(array
                    .Select(x => x?.GetValue<string>())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .Where(x => DocName.IsV2(x, suffix))
                    .Where(x => filter is null || filter.IsMatch(x)));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            reachable = false;
            logger.LogWarning("Doc-Katalog nicht von der API ladbar, nutze Platten-Cache: {Message}", ex.Message);
        }

        if (names.Count == 0)
        {
            names.AddRange(LocalCacheNames());
            reachable = false;
        }

        return names
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(name => new OpenApiDocInfo(name, DocName.ToShort(name), File.Exists(CacheFile(name)), reachable))
            .ToList();
    }

    /// <summary>Roh-JSON eines Dokuments (aus dem Speicher, sonst Platte, sonst API).</summary>
    public async Task<string> GetRawAsync(string doc, bool refresh = false, CancellationToken cancellationToken = default)
    {
        var name = DocName.ToV2(doc, options.Value.OpenApiSuffix);

        if (!refresh && _memory.TryGetValue(name, out var cached))
            return cached;

        await _gate.WaitAsync(cancellationToken);

        try
        {
            if (!refresh && _memory.TryGetValue(name, out cached))
                return cached;

            var file = CacheFile(name);

            if (!refresh && File.Exists(file))
            {
                var fromDisk = await File.ReadAllTextAsync(file, cancellationToken);

                if (IsUsable(fromDisk))
                {
                    _memory[name] = fromDisk;
                    return fromDisk;
                }
            }

            using var client = httpClientFactory.CreateClient(ClientName);

            string body;
            try
            {
                var response = await client.GetAsync($"{ApiUrl}{DocPath(name)}", cancellationToken);

                if (response.StatusCode == HttpStatusCode.NotFound)
                    throw new DevKitException($"OpenAPI-Dokument '{name}' gibt es nicht.", 404);

                response.EnsureSuccessStatusCode();
                body = await response.Content.ReadAsStringAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                // API weg → letzter Stand von Platte ist besser als ein leerer Explorer.
                if (File.Exists(file))
                {
                    logger.LogWarning("API nicht erreichbar ({Message}), nutze Cache für {Doc}", ex.Message, name);
                    var fromDisk = await File.ReadAllTextAsync(file, cancellationToken);
                    _memory[name] = fromDisk;
                    return fromDisk;
                }

                throw new DevKitException($"API nicht erreichbar für Dokument '{name}': {ex.Message}", 503, ex);
            }

            Directory.CreateDirectory(CacheDir);
            await File.WriteAllTextAsync(file, body, cancellationToken);

            _memory[name] = body;
            return body;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Holt alle Dokumente neu (nach einem API-Neustart) und liefert die Anzahl.</summary>
    public async Task<int> RefreshAsync(CancellationToken cancellationToken = default)
    {
        var docs  = await ListAsync(cancellationToken);
        var count = 0;

        foreach (var doc in docs)
        {
            try
            {
                await GetRawAsync(doc.Name, refresh: true, cancellationToken);
                count++;
            }
            catch (Exception ex)
            {
                logger.LogWarning("Dokument {Doc} nicht aktualisierbar: {Message}", doc.Name, ex.Message);
            }
        }

        return count;
    }

    private IEnumerable<string> LocalCacheNames()
    {
        if (!Directory.Exists(CacheDir))
            return [];

        return Directory
            .EnumerateFiles(CacheDir, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(x => x is not null && DocName.IsV2(x, options.Value.OpenApiSuffix))
            .Select(x => x!);
    }

    private static bool IsUsable(string json)
    {
        try
        {
            return JsonNode.Parse(json) is JsonObject o && (o["paths"] is JsonObject || o["openapi"] is not null);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
