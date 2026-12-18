using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DevKit.Core.Auth;
using DevKit.Core.Configuration;
using DevKit.Core.OpenApi;
using DevKit.Core.Scenarios;

namespace DevKit.Core.Context;

/// <summary>Ein Wert eines Kontext-Slots (z. B. ein Mandant): Wert, Anzeige, Zusatzinfo.</summary>
public sealed record ContextItem(string Value, string? Label, string? Description);

/// <summary>
/// Kontext-Slots aus <c>devkit.yaml</c> (ADR 0002): Quellen sind doc+op aus den
/// OpenAPI-Dokumenten oder ein fester Pfad, ausgeführt als konfigurierbarer
/// <c>as</c>-Benutzer, gemappt über items/label/value, mit optionalem Fallback.
/// Der Vorgänger kannte genau diesen einen Fall hart verdrahtet (orga: Mandanten
/// als SystemAdmin über admin.GetMandantenListe, Fallback GetMeineMandanten).
/// </summary>
public sealed class ContextSlotService(
    IHttpClientFactory httpClientFactory,
    DevTokenService tokens,
    OperationIndex operations,
    DevKitConfig config,
    IOptions<DevKitOptions> options,
    ILogger<ContextSlotService> logger)
{
    private sealed record CacheEntry(DateTimeOffset At, string? Source, IReadOnlyList<ContextItem> Items);

    private readonly ConcurrentDictionary<(string Slot, string User), CacheEntry> _cache = new();
    private volatile string? _lastSource;

    /// <summary>Woher die zuletzt gelieferte Liste stammt (doc.op, url oder cache).</summary>
    public string? Source => _lastSource;

    public IReadOnlyList<ContextSlotSection> Slots => config.Context;

    /// <summary>Primärer Slot (erste Definition) — der Wert geht als Header in Calls.</summary>
    public ContextSlotSection? Primary => config.Context.Count > 0 ? config.Context[0] : null;

    public ContextSlotSection ResolveSlot(string? name)
    {
        if (config.Context.Count == 0)
            throw new DevKitException("Dieses Projekt definiert keine Kontext-Slots (devkit.yaml: context).", 404);

        if (string.IsNullOrWhiteSpace(name))
            return Primary!;

        return config.Context.FirstOrDefault(s => s.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))
               ?? throw new DevKitException(
                   $"Kontext-Slot '{name}' ist nicht definiert. Slots: {string.Join(", ", config.Context.Select(s => s.Name))}.",
                   404);
    }

    /// <summary>Werte eines Slots; leer = Fallback-Quelle, falls definiert.</summary>
    public async Task<IReadOnlyList<ContextItem>> GetAsync(
        string? slotName = null,
        string? user = null,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        var slot      = ResolveSlot(slotName);
        var tokenUser = ResolveTokenUser(slot.Source, user);
        var maxAge    = TimeSpan.FromSeconds(Math.Max(0, slot.CacheSeconds));
        var key       = (slot.Name, tokenUser);

        if (!forceRefresh && _cache.TryGetValue(key, out var hit) && DateTimeOffset.UtcNow - hit.At < maxAge)
        {
            _lastSource = hit.Source is null ? "cache" : hit.Source + " (cache)";
            return hit.Items;
        }

        var (items, source) = await LoadAsync(slot, slot.Source, tokenUser, cancellationToken);

        if (items.Count == 0 && slot.Fallback is not null)
        {
            var fallbackUser = ResolveTokenUser(slot.Fallback, user);
            (items, source)  = await LoadAsync(slot, slot.Fallback, fallbackUser, cancellationToken);
        }

        _lastSource = source;
        _cache[key] = new CacheEntry(DateTimeOffset.UtcNow, source, items);

        return items;
    }

    private async Task<(IReadOnlyList<ContextItem>, string)> LoadAsync(
        ContextSlotSection slot,
        SlotSourceSection source,
        string tokenUser,
        CancellationToken cancellationToken)
    {
        var (path, label) = await ResolvePathAsync(source, cancellationToken);
        var url           = path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? path : options.Value.ApiUrl.TrimEnd('/') + path;

        var token = await tokens.GetTokenAsync(tokenUser, cancellationToken: cancellationToken);

        using var client = httpClientFactory.CreateClient(DocStore.ClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        foreach (var (name, value) in options.Value.ApiHeaders)
            request.Headers.TryAddWithoutValidation(name, value);

        JsonNode? node = null;
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Kontext-Quelle {Slot}: {Url} → {Status}", slot.Name, url, (int)response.StatusCode);
                return ([], label);
            }

            node = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning("Kontext-Quelle {Slot}: {Url} nicht lesbar: {Message}", slot.Name, url, ex.Message);
            return ([], label);
        }

        return (Map(node, source), label);
    }

    /// <summary>Quelle → anfragesfertiger Pfad: doc+op über den Operations-Index, sonst fester Pfad.</summary>
    private async Task<(string Path, string Label)> ResolvePathAsync(SlotSourceSection source, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(source.Url))
            return (source.Url, source.Url.TrimStart('/'));

        if (string.IsNullOrWhiteSpace(source.Doc) || string.IsNullOrWhiteSpace(source.Op))
            throw new DevKitException("Kontext-Quelle braucht doc+op oder url (devkit.yaml: context).", 500);

        var operation = await operations.ResolveAsync(source.Doc, source.Op, cancellationToken);
        var path      = operation.Path;

        foreach (var (name, value) in source.Params)
            path = path.Replace("{" + name + "}", Uri.EscapeDataString(value), StringComparison.OrdinalIgnoreCase);

        var unresolved = System.Text.RegularExpressions.Regex.Matches(path, @"\{[^}]+\}");
        if (unresolved.Count > 0)
            throw new DevKitException(
                $"Kontext-Quelle {source.Doc}.{source.Op} braucht Parameter {string.Join(", ", unresolved.Select(m => m.Value))} — in devkit.yaml bei source.params setzen.",
                400);

        return (path, $"{source.Doc}.{source.Op}");
    }

    private static IReadOnlyList<ContextItem> Map(JsonNode? root, SlotSourceSection source)
    {
        var nodes = JsonPathLite.Select(root, source.Items);

        return nodes
            .Select(node => node is null ? null : new ContextItem(
                ReadField(node, source.Value) ?? "",
                ReadField(node, source.Label),
                ReadField(node, "beschreibung") is { Length: > 0 } bes && bes != ReadField(node, source.Label) ? bes : null))
            .Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Value))
            .Select(x => x!)
            .GroupBy(x => x.Value, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(x => x.Label ?? x.Value, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Ausdruck ist ein JSONPath (startet mit <c>$</c>) oder ein einfacher Feldname.</summary>
    private static string? ReadField(JsonNode node, string expression)
    {
        if (node is JsonValue value)
            return expression == "$" ? value.ToString() : null;

        if (expression.StartsWith('$'))
            return JsonPathLite.First(node, expression)?.ToString();

        return node[expression]?.ToString();
    }

    private string ResolveTokenUser(SlotSourceSection source, string? requested)
    {
        var tokenUser = FirstNonBlank(requested, source.As, config.Auth.DefaultUser);

        return tokenUser ?? throw new DevKitException(
            "Kein Token-Benutzer: Slot ohne as gesetzt und auth.defaultUser ist leer (devkit.yaml).",
            400);
    }

    private static string? FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}
