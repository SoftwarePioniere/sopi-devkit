namespace DevKit.Core;

/// <summary>
/// Fehler, den die Workbench dem Benutzer verständlich zeigen kann (404 = gibt es nicht,
/// 400 = Anfrage unbrauchbar, 503 = API nicht erreichbar).
/// </summary>
public sealed class DevKitException(string message, int statusCode = 400, Exception? inner = null)
    : Exception(message, inner)
{
    public int StatusCode { get; } = statusCode;
}
