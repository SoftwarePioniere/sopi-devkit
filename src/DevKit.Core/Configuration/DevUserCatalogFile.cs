using System.Text.Json;

namespace DevKit.Core.Configuration;

/// <summary>
/// Liest nur die Benutzer-Schlüssel einer Katalog-Datei (gleiche Form wie das
/// <c>users/dev-users.json</c> des Vorgängers: Array von Objekten mit <c>key</c>).
/// Bewusst unabhängig vom Engine-Katalog — der Config-Loader darf nicht vom HTTP leben.
/// </summary>
public static class DevUserCatalogFile
{
    public static List<string> ReadKeys(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var keys = new List<string>();

        JsonElement users;
        if (document.RootElement.ValueKind == JsonValueKind.Array)
            users = document.RootElement;
        else if (document.RootElement.TryGetProperty("users", out var wrapped))
            users = wrapped;
        else
            return keys;

        foreach (var user in users.EnumerateArray())
        {
            if (user.ValueKind == JsonValueKind.String)
                keys.Add(user.GetString()!);
            else if (user.TryGetProperty("key", out var key))
                keys.Add(key.GetString() ?? "");
        }

        return keys.Where(k => !string.IsNullOrWhiteSpace(k)).ToList();
    }
}
