using System.Collections.Concurrent;

namespace DevKit.Core.Calls;

/// <summary>
/// In-Memory-History der letzten Calls (Plan 6.1). Bewusst nicht persistent:
/// nach einem Neustart ist die Workbench leer, die API aber unverändert — Replay geht über `.http`.
/// Zwei Ringe (ADR 0047): manuelle/Szenario-Calls und System-Calls (Health/Diagnose).
/// </summary>
public sealed class CallHistory(int capacity = 200, int systemCapacity = 50)
{
    private readonly LinkedList<ApiCallResult> _items = new();
    private readonly LinkedList<ApiCallResult> _systemItems = new();
    private readonly Lock _sync = new();

    public ApiCallResult Add(ApiCallResult result)
    {
        lock (_sync)
        {
            var ring         = result.System ? _systemItems : _items;
            var ringCapacity = result.System ? systemCapacity : capacity;

            ring.AddFirst(result);

            while (ring.Count > ringCapacity)
                ring.RemoveLast();
        }

        return result;
    }

    /// <summary>
    /// Neueste zuerst; optional nach Doc/Benutzer/Quelle gefiltert (ADR 0047).
    /// <paramref name="source"/> ist <c>all</c> (beide Ringe, Standard), <c>manual</c> oder
    /// <c>system</c>; die Prüfung des Werts liegt beim Endpoint.
    /// </summary>
    public IReadOnlyList<ApiCallResult> List(string? doc = null, string? user = null, int limit = 200,
        string? source = null)
    {
        lock (_sync)
            return Select(source)
                .OrderByDescending(x => x.Timestamp)
                .Where(x => doc is null || string.Equals(x.Doc, doc, StringComparison.OrdinalIgnoreCase))
                .Where(x => user is null || string.Equals(x.User, user, StringComparison.OrdinalIgnoreCase))
                .Take(Math.Clamp(limit, 1, capacity + systemCapacity))
                .ToList();
    }

    public ApiCallResult? Find(string id)
    {
        lock (_sync)
            return _items.FirstOrDefault(x => x.Id == id) ?? _systemItems.FirstOrDefault(x => x.Id == id);
    }

    public int Clear()
    {
        lock (_sync)
        {
            var count = _items.Count + _systemItems.Count;

            _items.Clear();
            _systemItems.Clear();

            return count;
        }
    }

    private IEnumerable<ApiCallResult> Select(string? source) => source?.Trim().ToLowerInvariant() switch
    {
        "system" => _systemItems,
        "manual" => _items,
        _        => _items.Concat(_systemItems)
    };
}
