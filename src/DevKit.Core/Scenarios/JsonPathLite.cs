using System.Text.Json.Nodes;

namespace DevKit.Core.Scenarios;

/// <summary>
/// JSONPath-Teilmenge für <c>save</c> und <c>assert</c>. Bewusst klein und ohne Abhängigkeit:
/// <c>$</c>, <c>.name</c>, <c>['name']</c>, <c>[0]</c>, <c>[*]</c>, <c>.*</c> und Kombinationen.
/// Filter-Ausdrücke (<c>[?(@.x=='y')]</c>) gibt es nicht — dafür steht <c>where</c> am Schritt.
/// </summary>
public static class JsonPathLite
{
    private abstract record Segment;

    private sealed record Property(string Name) : Segment;

    private sealed record Index(int Value) : Segment;

    private sealed record Wildcard : Segment;

    /// <summary>Alle Treffer eines Pfads; <c>$</c> auf einem Objekt liefert genau dieses Objekt.</summary>
    public static IReadOnlyList<JsonNode?> Select(JsonNode? root, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new DevKitException("JSONPath ist leer.", 400);

        if (path.Trim() == "$")
            return [root];

        var segments = Parse(path);
        var current  = new List<JsonNode?> { root };

        foreach (var segment in segments)
        {
            var next = new List<JsonNode?>();

            foreach (var node in current)
            {
                switch (segment)
                {
                    case Property property when node is JsonObject obj && obj.TryGetPropertyValue(property.Name, out var value):
                        next.Add(value);
                        break;

                    case Index index when node is JsonArray array && index.Value < array.Count:
                        next.Add(array[index.Value]);
                        break;

                    case Wildcard when node is JsonArray array:
                        next.AddRange(array);
                        break;

                    case Wildcard when node is JsonObject obj:
                        next.AddRange(obj.Select(x => x.Value));
                        break;
                }
            }

            current = next;
        }

        return current;
    }

    /// <summary>Erster Treffer oder <c>null</c> — für <c>save</c>.</summary>
    public static JsonNode? First(JsonNode? root, string path) => Select(root, path).FirstOrDefault();

    /// <summary>
    /// Filtert eine Antwort auf die Objekte, die alle <paramref name="where"/>-Paare erfüllen.
    /// <c>{ titel: "Erste Hilfe" }</c> vergleicht flache Eigenschaften (Text ohne Groß-/Kleinschreibung).
    /// </summary>
    public static JsonNode? Filter(JsonNode? root, JsonObject? where)
    {
        if (where is null || where.Count == 0)
            return root;

        if (root is JsonArray array)
            return new JsonArray(array.Where(item => Matches(item, where)).Select(item => item?.DeepClone()).ToArray());

        return Matches(root, where) ? root : null;
    }

    public static bool Matches(JsonNode? node, JsonObject where)
    {
        if (node is not JsonObject obj)
            return false;

        foreach (var (key, expected) in where)
        {
            if (!obj.TryGetPropertyValue(key, out var actual))
                return false;

            if (!JsonValues.Equal(actual, expected))
                return false;
        }

        return true;
    }

    private static List<Segment> Parse(string path)
    {
        var text     = path.Trim();
        var segments = new List<Segment>();
        var index    = 0;

        if (text.StartsWith('$'))
            index = 1;

        while (index < text.Length)
        {
            var current = text[index];

            if (current == '.')
            {
                index++;

                if (index < text.Length && text[index] == '*')
                {
                    segments.Add(new Wildcard());
                    index++;
                    continue;
                }

                var start = index;

                while (index < text.Length && text[index] != '.' && text[index] != '[')
                    index++;

                if (index == start)
                    throw new DevKitException($"JSONPath '{path}' ist unbrauchbar.", 400);

                segments.Add(new Property(text[start..index]));
                continue;
            }

            if (current == '[')
            {
                var close = text.IndexOf(']', index);

                if (close < 0)
                    throw new DevKitException($"JSONPath '{path}' hat keine schließende Klammer.", 400);

                var inner = text[(index + 1)..close].Trim();
                index = close + 1;

                if (inner == "*")
                {
                    segments.Add(new Wildcard());
                    continue;
                }

                if (int.TryParse(inner, out var number))
                {
                    segments.Add(new Index(number));
                    continue;
                }

                if (inner.Length >= 2
                    && (inner[0] == '\'' || inner[0] == '"')
                    && inner[^1] == inner[0])
                {
                    segments.Add(new Property(inner[1..^1]));
                    continue;
                }

                throw new DevKitException($"JSONPath '{path}': '{inner}' wird nicht unterstützt.", 400);
            }

            if (char.IsWhiteSpace(current))
            {
                index++;
                continue;
            }

            throw new DevKitException($"JSONPath '{path}' ist ab Zeichen {index} unbrauchbar.", 400);
        }

        return segments;
    }
}
