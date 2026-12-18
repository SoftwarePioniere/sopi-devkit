using System.Text.Json.Nodes;

namespace DevKit.Core.Scenarios;

/// <summary>Ein Lauf, so wie ihn die SPA anzeigt (Liste, Timeline, Detail).</summary>
public sealed class RunReport
{
    public required string Id { get; set; }

    public required string ScenarioId { get; set; }

    public required string Title { get; set; }

    public required DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary><c>running</c>, <c>ok</c>, <c>failed</c> oder <c>cancelled</c>.</summary>
    public string Status { get; set; } = "running";

    public required string Mandant { get; set; }

    public required string MandantMode { get; set; }

    /// <summary>Standard-Benutzer des Laufs (das <c>as</c> des Szenarios).</summary>
    public required string User { get; set; }

    public double DurationMs { get; set; }

    public string? Error { get; set; }

    [JsonIgnore]
    public int StepCount => Steps.Count;

    [JsonIgnore]
    public int FailedCount => Steps.Sum(x => x.FailedCount);

    public List<StepReport> Steps { get; set; } = [];

    public Dictionary<string, JsonNode?> Variables { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class StepReport
{
    public int Index { get; set; }

    public required string Name { get; set; }

    /// <summary><c>call</c>, <c>lookup</c>, <c>macro</c>.</summary>
    public required string Kind { get; set; }

    public string? Doc { get; set; }

    public string? Op { get; set; }

    public string? Method { get; set; }

    public string? Url { get; set; }

    public string? User { get; set; }

    public string Status { get; set; } = "running";

    public int? StatusCode { get; set; }

    public double DurationMs { get; set; }

    public string? RequestBody { get; set; }

    public string? ResponseBody { get; set; }

    public string? Error { get; set; }

    public string? SkipReason { get; set; }

    public Dictionary<string, string?> Saved { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public List<VerifyReport> Verifies { get; set; } = [];

    /// <summary>Live-Signale eines <c>signal:</c>-Schritts (ADR 0029).</summary>
    public List<SignalReport> Signals { get; set; } = [];

    public List<StepReport> Children { get; set; } = [];

    [JsonIgnore]
    public int FailedCount => (Status == "failed" ? 1 : 0) + Children.Sum(x => x.FailedCount);
}

/// <summary>Ein live empfangenes Signal (ADR 0029).</summary>
public sealed class SignalReport
{
    public DateTimeOffset ReceivedAt { get; set; }

    public string? Room { get; set; }

    public string? On { get; set; }

    /// <summary>Methode/Event-Name: <c>Message</c>, <c>Notitfy</c> oder <c>room-on</c>.</summary>
    public string? Method { get; set; }

    public JsonNode? Payload { get; set; }
}

public sealed class VerifyReport
{
    public required string Doc { get; set; }

    public required string Op { get; set; }

    public string Status { get; set; } = "running";

    public int Attempts { get; set; }

    public double DurationMs { get; set; }

    public int? StatusCode { get; set; }

    public string? Error { get; set; }

    public List<AssertResult> Asserts { get; set; } = [];
}

/// <summary>Live-Ereignis eines Laufs (SSE).</summary>
public sealed record RunEvent(string Type, DateTimeOffset At, string? Step, object? Data = null);
