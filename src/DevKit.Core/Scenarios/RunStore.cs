using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DevKit.Core.Configuration;

namespace DevKit.Core.Scenarios;

/// <summary>
/// Hält die letzten Läufe im Speicher, schreibt abgeschlossene Reports unter <c>.data/runs</c>
/// (damit ein Neustart die Historie nicht verliert) und verteilt Live-Ereignisse an SSE-Clients.
/// </summary>
public sealed class RunStore(IOptions<DevKitOptions> options, ILogger<RunStore> logger)
{
    private readonly ConcurrentDictionary<string, RunReport> _runs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _snapshots = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, List<Channel<RunEvent>>> _subscribers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _sync = new();

    private string RunDirectory => DevKitPaths.Resolve(options.Value.RunDir, ".data/runs");

    public RunReport Add(RunReport report)
    {
        _runs[report.Id] = report;
        Trim();

        return report;
    }

    public RunReport? Get(string id) => _runs.TryGetValue(id, out var run) ? run : null;

    /// <summary>Neueste zuerst; abgeschlossene Läufe kommen nach einem Neustart aus <c>.data/runs</c>.</summary>
    public IReadOnlyList<RunReport> List(int limit = 25)
    {
        LoadFromDisk();

        lock (_sync)
            return _runs.Values
                .OrderByDescending(x => x.StartedAt)
                .Take(Math.Clamp(limit, 1, 200))
                .ToList();
    }

    public void Publish(RunReport report, string type, string? step = null, object? data = null)
    {
        Snapshot(report);

        var runEvent = new RunEvent(type, DateTimeOffset.UtcNow, step, data);

        if (!_subscribers.TryGetValue(report.Id, out var channels))
            return;

        lock (channels)
        {
            foreach (var channel in channels)
                channel.Writer.TryWrite(runEvent);
        }
    }

    /// <summary>
    /// Der zuletzt serialisierte Stand des Laufs. Die API liest ausschließlich diesen String:
    /// so kann ein laufender Lauf weiter mutiert werden, ohne dass die Serialisierung stolpert.
    /// </summary>
    public string? GetJson(string id) => _snapshots.TryGetValue(id, out var json) ? json : null;

    private void Snapshot(RunReport report)
    {
        try
        {
            _snapshots[report.Id] = JsonSerializer.Serialize(report, JsonOptions);
        }
        catch (Exception ex)
        {
            logger.LogDebug("Snapshot für {Run} nicht erzeugt: {Message}", report.Id, ex.Message);
        }
    }

    /// <summary>Ein eigener Kanal pro SSE-Verbindung; wird beim Beenden abgemeldet.</summary>
    public (ChannelReader<RunEvent> Reader, Action Unsubscribe) Subscribe(string runId)
    {
        var channel  = Channel.CreateUnbounded<RunEvent>(new UnboundedChannelOptions { SingleReader = true });
        var channels = _subscribers.GetOrAdd(runId, _ => []);

        lock (channels)
            channels.Add(channel);

        return (channel.Reader, () =>
        {
            lock (channels)
                channels.Remove(channel);

            channel.Writer.TryComplete();
        });
    }

    public void Complete(RunReport report)
    {
        report.FinishedAt ??= DateTimeOffset.UtcNow;
        report.DurationMs   =  report.FinishedAt.Value.Subtract(report.StartedAt).TotalMilliseconds;

        Persist(report);
        Publish(report, "run.finished", null, new { report.Status, report.DurationMs });
        if (_subscribers.TryGetValue(report.Id, out var channels))
        {
            lock (channels)
                foreach (var channel in channels)
                    channel.Writer.TryComplete();
        }
    }

    public int Clear()
    {
        var count = _runs.Count;
        _runs.Clear();
        _snapshots.Clear();
        return count;
    }

    private void Persist(RunReport report)
    {
        try
        {
            Directory.CreateDirectory(RunDirectory);

            var file = Path.Combine(RunDirectory, report.Id + ".json");
            File.WriteAllText(file, JsonSerializer.Serialize(report, JsonOptions));
        }
        catch (Exception ex)
        {
            logger.LogWarning("Lauf {Run} nicht gespeichert: {Message}", report.Id, ex.Message);
        }
    }

    private void LoadFromDisk()
    {
        if (!Directory.Exists(RunDirectory))
            return;

        foreach (var file in Directory.EnumerateFiles(RunDirectory, "*.json").TakeLast(50))
        {
            var id = Path.GetFileNameWithoutExtension(file);

            if (_runs.ContainsKey(id))
                continue;

            try
            {
                var json = File.ReadAllText(file);

                if (JsonSerializer.Deserialize<RunReport>(json, JsonOptions) is { } report)
                {
                    // Ein Lauf, der beim Beenden des Hosts noch lief, wird nie fertig.
                    if (report.Status == "running")
                        report.Status = "cancelled";

                    _runs[id] = report;
                    _snapshots.TryAdd(id, json);
                }
            }
            catch (Exception ex)
            {
                logger.LogDebug("Lauf {File} nicht lesbar: {Message}", file, ex.Message);
            }
        }
    }

    private void Trim()
    {
        var finished = _runs.Values
            .Where(x => x.Status != "running")
            .OrderByDescending(x => x.StartedAt)
            .Skip(50)
            .Select(x => x.Id)
            .ToList();

        foreach (var id in finished)
        {
            _runs.TryRemove(id, out _);
            _snapshots.TryRemove(id, out _);
        }
    }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
}
