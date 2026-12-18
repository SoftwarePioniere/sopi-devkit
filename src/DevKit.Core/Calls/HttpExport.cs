namespace DevKit.Core.Calls;

/// <summary>
/// Erzeugt aus einem Call eine ausführbare <c>.http</c>-Datei (Rider/VS Code REST Client).
/// Das Token wird bewusst im Klartext eingesetzt: die Datei soll ohne Nacharbeit laufen
/// (Dev-Token, 8 h gültig, Fake-Signatur — ADR 0003).
/// </summary>
public static class HttpExport
{
    public static string Build(ApiCallResult result, string accessToken)
    {
        var lines = new List<string>();

        lines.Add($"# Devkit {result.Timestamp:yyyy-MM-dd HH:mm:ss}Z — {result.User}"
                  + (result.Mandant is null ? "" : $"@{result.Mandant}")
                  + $" → {result.Status} in {result.DurationMs} ms");
        lines.Add("# Token läuft ab — neu holen mit: scripts/dev.sh token " + result.User);
        lines.Add("");

        var key = result.Doc is null ? "" : $"{result.Doc}.{result.OperationId}";
        lines.Add($"### {key}");

        var url = result.Url;
        var querySplit = url.IndexOf('?');

        if (querySplit > 0)
        {
            lines.Add($"{result.Method} {url[..querySplit]}");
            foreach (var pair in url[(querySplit + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
                lines.Add($"?{pair}");
        }
        else
        {
            lines.Add($"{result.Method} {url}");
        }

        lines.Add("Authorization: Bearer " + accessToken);

        foreach (var (name, value) in result.RequestHeaders)
        {
            if (name.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                continue;

            lines.Add($"{name}: {value}");
        }

        if (result.RequestBody is not null)
        {
            lines.Add("");
            lines.Add(result.RequestBody);
        }

        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }
}
