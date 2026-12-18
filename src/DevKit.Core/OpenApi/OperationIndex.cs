using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace DevKit.Core.OpenApi;

/// <summary>
/// Flacher Index aller Operationen aus allen <c>-v2</c>-Dokumenten, geschlüsselt über
/// <c>(doc, operationId)</c> (ADR 0005). Wird pro Dokument einmal geparst und im Speicher gehalten.
/// </summary>
public sealed class OperationIndex(DocStore store, ILogger<OperationIndex> logger)
{
    private static readonly string[] HttpMethods = ["get", "post", "put", "patch", "delete", "head", "options"];

    private readonly ConcurrentDictionary<string, IReadOnlyList<OperationDescriptor>> _byDoc =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Operationen, optional auf ein Dokument eingeschränkt.</summary>
    public async Task<IReadOnlyList<OperationDescriptor>> GetAsync(
        string? doc = null,
        bool refresh = false,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(doc))
            return await GetForDocAsync(doc, refresh, cancellationToken);

        var docs  = await store.ListAsync(cancellationToken);
        var index = new List<OperationDescriptor>(256);

        foreach (var info in docs)
        {
            try
            {
                index.AddRange(await GetForDocAsync(info.Name, refresh, cancellationToken));
            }
            catch (Exception ex)
            {
                logger.LogWarning("Dokument {Doc} nicht indexierbar: {Message}", info.Name, ex.Message);
            }
        }

        return index;
    }

    public async Task<IReadOnlyList<OperationDescriptor>> GetForDocAsync(
        string doc,
        bool refresh = false,
        CancellationToken cancellationToken = default)
    {
        var name = DocName.ToV2(doc);

        if (!refresh && _byDoc.TryGetValue(name, out var cached))
            return cached;

        await _gate.WaitAsync(cancellationToken);

        try
        {
            if (!refresh && _byDoc.TryGetValue(name, out cached))
                return cached;

            var json    = await store.GetRawAsync(name, refresh, cancellationToken);
            var parsed  = Parse(name, json);
            _byDoc[name] = parsed;
            return parsed;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Löst <c>doc</c> + <c>operationId</c> auf. Ohne Doc wird nur ein global eindeutiger Treffer
    /// akzeptiert — sonst eine verständliche Fehlermeldung mit Kandidaten (ADR 0005).
    /// </summary>
    public async Task<OperationDescriptor> ResolveAsync(
        string? doc,
        string operationId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(operationId))
            throw new DevKitException("operationId fehlt.", 400);

        // Kurzform "veranstaltungen.CreateVeranstaltungAdmin" oder "veranstaltungen-v2.X"
        if (string.IsNullOrWhiteSpace(doc) && operationId.Contains('.', StringComparison.Ordinal))
        {
            var dot = operationId.IndexOf('.');
            doc           = operationId[..dot];
            operationId   = operationId[(dot + 1)..];
        }

        if (!string.IsNullOrWhiteSpace(doc))
        {
            var ops = await GetForDocAsync(doc, cancellationToken: cancellationToken);
            var op  = ops.FirstOrDefault(x => string.Equals(x.OperationId, operationId, StringComparison.OrdinalIgnoreCase))
                      ?? throw new DevKitException(
                          $"Operation '{operationId}' gibt es in '{DocName.ToV2(doc)}' nicht.", 404);

            return op;
        }

        var all = await GetAsync(cancellationToken: cancellationToken);
        var hits = all
            .Where(x => string.Equals(x.OperationId, operationId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return hits.Count switch
        {
            1 => hits[0],
            0 => throw new DevKitException($"Operation '{operationId}' gibt es in keinem Dokument.", 404),
            _ => throw new DevKitException(
                $"Operation '{operationId}' ist mehrdeutig — bitte doc angeben. Kandidaten: "
                + string.Join(", ", hits.Select(x => x.Doc).Distinct(StringComparer.OrdinalIgnoreCase)),
                400)
        };
    }

    public void Invalidate(string? doc = null)
    {
        if (string.IsNullOrWhiteSpace(doc))
            _byDoc.Clear();
        else
            _byDoc.TryRemove(DocName.ToV2(doc), out _);
    }

    private static IReadOnlyList<OperationDescriptor> Parse(string doc, string json)
    {
        var root = JsonNode.Parse(json) as JsonObject
                   ?? throw new DevKitException($"Dokument '{doc}' ist kein JSON-Objekt.", 500);

        var globalSecurity = root["security"];
        var result         = new List<OperationDescriptor>();

        if (root["paths"] is not JsonObject paths)
            return result;

        foreach (var (path, pathItemNode) in paths)
        {
            if (pathItemNode is not JsonObject pathItem)
                continue;

            var pathParams = pathItem["parameters"] as JsonArray;

            foreach (var (method, opNode) in pathItem)
            {
                if (!HttpMethods.Contains(method, StringComparer.OrdinalIgnoreCase) || opNode is not JsonObject op)
                    continue;

                var operationId = op["operationId"]?.GetValue<string>();

                if (string.IsNullOrWhiteSpace(operationId))
                    operationId = $"{method.ToUpperInvariant()} {path}";

                var security     = op["security"] ?? globalSecurity;
                var requiresAuth = security is not JsonArray { Count: 0 };

                var parameters = CollectParameters(root, path, op, pathParams);

                var tags = (op["tags"] as JsonArray)?
                    .Select(t => t?.GetValue<string>())
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t!)
                    .ToList() ?? [];

                result.Add(new OperationDescriptor(
                    doc,
                    operationId,
                    method.ToUpperInvariant(),
                    path,
                    op["summary"]?.GetValue<string>(),
                    op["description"]?.GetValue<string>(),
                    tags,
                    requiresAuth,
                    op["requestBody"] is JsonObject { } body
                    && body["content"] is JsonObject { Count: > 0 },
                    parameters));
            }
        }

        return result;
    }

    private static List<OperationParameter> CollectParameters(
        JsonObject root,
        string path,
        JsonObject op,
        JsonArray? pathParams)
    {
        var list = new List<OperationParameter>();
        var seen = new HashSet<(string, string)>();

        void Add(JsonNode? node)
        {
            var param = ResolveRef(root, node) as JsonObject;
            if (param is null)
                return;

            var name = param["name"]?.GetValue<string>();
            var @in  = param["in"]?.GetValue<string>();

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(@in))
                return;

            if (!seen.Add((name, @in)))
                return;

            var schema = ResolveRef(root, param["schema"]) as JsonObject;

            var enumValues = (schema?["enum"] as JsonArray)?
                .Select(e => e is null ? null : Render(e))
                .Where(e => e is not null)
                .Select(e => e!)
                .ToList() ?? [];

            var example = Render(param["example"] ?? schema?["example"] ?? (enumValues.Count > 0 ? enumValues[0] : null));

            list.Add(new OperationParameter(
                name,
                @in,
                param["required"]?.GetValue<bool>() ?? @in == "path",
                schema?["type"]?.GetValue<string>(),
                schema?["format"]?.GetValue<string>(),
                param["description"]?.GetValue<string>(),
                enumValues,
                example));
        }

        if (pathParams is not null)
            foreach (var p in pathParams)
                Add(p);

        if (op["parameters"] is JsonArray opParams)
            foreach (var p in opParams)
                Add(p);

        // Pfadplatzhalter ohne Parameter-Definition ergänzen (kommt in der API vor).
        foreach (var placeholder in PathPlaceholders(path))
        {
            if (list.Any(p => p.In == "path" && p.Name == placeholder))
                continue;

            list.Add(new OperationParameter(placeholder, "path", true, "string", null, null, [], null));
        }

        return list;
    }

    internal static IEnumerable<string> PathPlaceholders(string path)
    {
        var start = 0;

        while (true)
        {
            var open = path.IndexOf('{', start);
            if (open < 0)
                yield break;

            var close = path.IndexOf('}', open);
            if (close < 0)
                yield break;

            yield return path[(open + 1)..close];
            start = close + 1;
        }
    }

    private static JsonNode? ResolveRef(JsonObject root, JsonNode? node)
    {
        var current = node;

        for (var depth = 0; depth < 10 && current is JsonObject obj; depth++)
        {
            var reference = obj["$ref"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(reference) || !reference.StartsWith("#/", StringComparison.Ordinal))
                return current;

            JsonNode? target = root;

            foreach (var segment in reference[2..].Split('/'))
            {
                target = (target as JsonObject)?[segment.Replace("~1", "/").Replace("~0", "~")];
                if (target is null)
                    return current;
            }

            current = target;
        }

        return current;
    }

    private static string? Render(JsonNode? node) => node switch
    {
        null => null,
        JsonValue v => v.ToString(),
        _ => node.ToJsonString()
    };
}
