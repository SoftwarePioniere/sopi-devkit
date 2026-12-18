namespace DevKit.Core.OpenApi;

/// <summary>
/// Namensregeln für OpenAPI-Dokumente (orga-ADR 0005, in sopi als Konvention
/// übernommen): die Referenz-API liefert je Modul <c>&lt;name&gt;-v1-oa2_0</c>,
/// <c>&lt;name&gt;-v1-oa3_1</c> und <c>&lt;name&gt;-v2</c>. Das Devkit nutzt
/// standardmäßig das Suffix aus <c>api.openApi.suffix</c> (Default <c>-v2</c>) und
/// nennt das Dokument meist ohne Suffix.
/// </summary>
public static class DocName
{
    public const string V2Suffix = "-v2";

    /// <summary>Normalisiert eine Dokument-Angabe auf den vollständigen Namen mit Suffix.</summary>
    public static string ToV2(string name, string suffix = V2Suffix)
    {
        var trimmed = (name ?? string.Empty).Trim();

        if (trimmed.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^".json".Length];

        // v1-Varianten werden bewusst nicht unterstützt (orga-ADR 0005) — sauber auf das
        // konfigurierte Suffix abbilden, damit ein Tippfehler eine verständliche
        // Fehlermeldung erzeugt statt eines 404.
        var v1 = trimmed.IndexOf("-v1", StringComparison.OrdinalIgnoreCase);
        if (v1 > 0)
            trimmed = trimmed[..v1];

        return trimmed.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : trimmed + suffix;
    }

    /// <summary>Anzeigename ohne Versionssuffix (<c>veranstaltungen</c>).</summary>
    public static string ToShort(string name, string suffix = V2Suffix) =>
        name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? name[..^suffix.Length]
            : name;

    /// <summary>Ist das ein vom Devkit unterstütztes Dokument (konfiguriertes Suffix, kein v1-Mischling)?</summary>
    public static bool IsV2(string name, string suffix = V2Suffix) =>
        name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
        && !name.Contains("-v1-", StringComparison.OrdinalIgnoreCase);
}
