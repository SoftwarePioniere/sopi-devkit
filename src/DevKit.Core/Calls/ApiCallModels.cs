using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace DevKit.Core.Calls;

/// <summary>
/// Eine Anfrage an die API, so wie sie Explorer, History-Replay und (ab Phase 2) Szenarien stellen.
/// <c>doc</c> + <c>operationId</c> sind die stabile Adresse; <c>path</c> darf abweichen (Handle-Varianten).
/// </summary>
public sealed record ApiCallRequest
{
    public string? Doc { get; init; }

    public string? OperationId { get; init; }

    public string? Method { get; init; }

    public string? Path { get; init; }

    /// <summary>Werte für <c>{platzhalter}</c> im Pfad.</summary>
    public Dictionary<string, string>? PathParams { get; init; }

    public Dictionary<string, string>? Query { get; init; }

    /// <summary>Zusätzliche/überschreibende Header. <c>Authorization</c> und <c>MandantId</c> setzt der Host.</summary>
    public Dictionary<string, string>? Headers { get; init; }

    /// <summary>Body als JSON-Wert (Objekt, Array oder Skalar) — wird unverändert serialisiert.</summary>
    public JsonNode? Body { get; init; }

    /// <summary>Body als Rohtext (z. B. für Formulare) — gewinnt gegen <see cref="Body"/>.</summary>
    public string? RawBody { get; init; }

    public string? ContentType { get; init; }

    /// <summary>Benutzer (Key oder Mail); ohne Angabe gilt der Workbench-Kontext.</summary>
    public string? User { get; init; }

    /// <summary>Mandant; ohne Angabe gilt der Workbench-Kontext.</summary>
    public string? Mandant { get; init; }

    /// <summary>
    /// Herkunft des Calls (ADR 0047). Nur der Host setzt das Flag; bewusst nicht Teil des
    /// Request-Vertrags, damit ein Explorer-Aufruf sich nicht als System-Call ausgeben kann.
    /// </summary>
    [JsonIgnore]
    public bool System { get; init; }
}

/// <summary>Antwort auf einen direkten Call — inklusive Timing und dessen, was gesendet wurde.</summary>
public sealed record ApiCallResult
{
    public required string Id { get; init; }

    public required DateTimeOffset Timestamp { get; init; }

    public string? Doc { get; init; }

    public string? OperationId { get; init; }

    public required string Method { get; init; }

    public required string Url { get; init; }

    public required Dictionary<string, string> RequestHeaders { get; init; }

    public string? RequestBody { get; init; }

    public int Status { get; init; }

    public bool IsSuccess { get; init; }

    public string? ContentType { get; init; }

    public string? ResponseBody { get; init; }

    public bool Truncated { get; init; }

    public double DurationMs { get; init; }

    public required string User { get; init; }

    public string? Mandant { get; init; }

    public string? Error { get; init; }

    /// <summary>Herkunft des Calls (ADR 0047): <c>true</c> nur für Diagnose/Health-Verkehr.</summary>
    public bool System { get; init; }

    public string Key => Doc is null ? "" : $"{Doc}.{OperationId}";
}
