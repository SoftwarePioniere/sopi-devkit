using System.Globalization;
using System.Text.Json.Nodes;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace DevKit.Core.Scenarios;

/// <summary>
/// Liest YAML und wandelt es in <see cref="JsonNode"/> um. Die Szenario-Engine arbeitet nur noch
/// mit JSON: Body, Asserts und Variablen sind damit dieselbe Datenstruktur wie in der API.
/// </summary>
public static class YamlJson
{
    public static JsonNode? ParseFile(string path)
    {
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (YamlException ex)
        {
            throw new DevKitException($"{Path.GetFileName(path)}: YAML-Fehler in Zeile {ex.Start.Line}: {ex.Message}", 400, ex);
        }
    }

    public static JsonNode? Parse(string yaml)
    {
        var stream = new YamlStream();
        using var reader = new StringReader(yaml);
        stream.Load(reader);

        if (stream.Documents.Count == 0)
            return null;

        if (stream.Documents.Count > 1)
            throw new DevKitException("Eine YAML-Datei darf nur ein Dokument enthalten.", 400);

        return Convert(stream.Documents[0].RootNode);
    }

    private static JsonNode? Convert(YamlNode node) => node switch
    {
        YamlScalarNode scalar => ConvertScalar(scalar),
        YamlSequenceNode sequence => new JsonArray(sequence.Children.Select(Convert).ToArray()),
        YamlMappingNode mapping => ConvertMapping(mapping),
        _ => null
    };

    private static JsonObject ConvertMapping(YamlMappingNode mapping)
    {
        var result = new JsonObject();

        foreach (var (key, value) in mapping.Children)
        {
            var name = key is YamlScalarNode { Value: { } text }
                ? text
                : throw new DevKitException("YAML-Mapping-Schlüssel müssen Text sein.", 400);

            result[name] = Convert(value);
        }

        return result;
    }

    /// <summary>
    /// Nur unquotierte Skalare werden typisiert. <c>"101"</c> bleibt Text, <c>101</c> wird Zahl —
    /// dieselbe Regel wie in JSON-Dokumenten, und Pflicht für IDs mit führenden Nullen.
    /// </summary>
    private static JsonNode? ConvertScalar(YamlScalarNode scalar)
    {
        var value = scalar.Value;

        if (value is null)
            return null;

        if (scalar.Style is not ScalarStyle.Plain and not ScalarStyle.Any)
            return JsonValue.Create(value);

        var tag = scalar.Tag.IsEmpty ? string.Empty : scalar.Tag.Value;

        return tag switch
        {
            "tag:yaml.org,2002:null" or "!!null" => null,
            "tag:yaml.org,2002:bool" or "!!bool" => JsonValue.Create(bool.Parse(value)),
            "tag:yaml.org,2002:int" or "!!int" => Number(value),
            "tag:yaml.org,2002:float" or "!!float" => Double(value),
            "" => InferPlain(value),
            _ => JsonValue.Create(value)
        };
    }

    private static JsonNode? InferPlain(string value)
    {
        if (value.Length == 0)
            return JsonValue.Create(string.Empty);

        if (value is "null" or "~")
            return null;

        if (value is "true" or "True" or "TRUE")
            return JsonValue.Create(true);

        if (value is "false" or "False" or "FALSE")
            return JsonValue.Create(false);

        // führende Nullen bleiben Text: Mandant- und Rollen-IDs wie 007 sind keine Zahl.
        if (long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            && !(value.Length > 1 && value[0] == '0'))
            return JsonValue.Create(number);

        if (value.Contains('.', StringComparison.Ordinal)
            && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var real))
            return JsonValue.Create(real);

        return JsonValue.Create(value);
    }

    private static JsonNode? Number(string value) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? JsonValue.Create(number)
            : Double(value);

    private static JsonNode? Double(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var real)
            ? JsonValue.Create(real)
            : throw new DevKitException($"'{value}' ist keine Zahl.", 400);
}
