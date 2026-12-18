namespace DevKit.Core.OpenApi;

/// <summary>Ein Parameter einer Operation (Pfad, Query, Header, Cookie).</summary>
public sealed record OperationParameter(
    string Name,
    string In,
    bool Required,
    string? Type,
    string? Format,
    string? Description,
    IReadOnlyList<string> Enum,
    string? Example);

/// <summary>
/// Eine Operation aus einem <c>-v2</c>-Dokument, adressiert über <c>(Doc, OperationId)</c>
/// — operationIds sind nur pro Dokument eindeutig (ADR 0005).
/// </summary>
public sealed record OperationDescriptor(
    string Doc,
    string OperationId,
    string Method,
    string Path,
    string? Summary,
    string? Description,
    IReadOnlyList<string> Tags,
    bool RequiresAuth,
    bool HasBody,
    IReadOnlyList<OperationParameter> Parameters)
{
    /// <summary>Eindeutiger Schlüssel über alle Dokumente (für UI-Auswahl und History).</summary>
    public string Key => $"{Doc}.{OperationId}";

    public string FullKey => $"{Doc}.{OperationId}";
}
