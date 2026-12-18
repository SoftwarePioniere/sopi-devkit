using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DevKit.Core.Scenarios;

/// <summary>Ein einzelnes Prüfergebnis, mit Diff-Material für die UI.</summary>
public sealed record AssertResult(string Path, string? Expected, string? Actual, bool Passed, string? Message);

/// <summary>
/// Asserts aus dem Szenario-Schema (Runbook): Gleichheit als Kurzform, sonst Operatoren.
/// Alles, was nicht passt, liefert eine Zeile mit Erwartung und Ist-Wert — nie ein stiller Pass.
/// </summary>
public static class Asserts
{
    private static readonly HashSet<string> operators =
    [
        "equals", "notEquals", "contains", "notContains", "exists", "notExists", "notEmpty",
        "matches", "length", "count", "every", "unordered"
    ];

    public static List<AssertResult> Evaluate(JsonNode? body, JsonObject? spec)
    {
        var result = new List<AssertResult>();

        if (spec is null)
            return result;

        foreach (var (path, expected) in spec)
        {
            var matches = JsonPathLite.Select(body, path);

            // Kein Wildcard im Pfad: der erste Treffer ist der Wert. Wildcard: die Treffermenge.
            var actual = path.Contains('*', StringComparison.Ordinal)
                ? new JsonArray(matches.Select(x => x?.DeepClone()).ToArray())
                : matches.FirstOrDefault();

            foreach (var outcome in EvaluateValue(path, actual, expected))
                result.Add(outcome);
        }

        return result;
    }

    /// <summary>Prüft einen einzelnen Wert — auch von <c>every</c> genutzt.</summary>
    public static IEnumerable<AssertResult> EvaluateValue(string path, JsonNode? actual, JsonNode? expected)
    {
        if (expected is JsonObject obj && obj.Any(x => operators.Contains(x.Key)))
        {
            foreach (var (op, operand) in obj)
            {
                if (op == "every")
                {
                    foreach (var outcome in Every(path, actual, operand))
                        yield return outcome;

                    continue;
                }

                yield return Operator(path, op, actual, operand);
            }

            yield break;
        }

        var passed = JsonValues.Equal(actual, expected);

        yield return new AssertResult(
            path,
            JsonValues.AsText(expected) ?? expected?.ToJsonString() ?? "null",
            JsonValues.AsText(actual) ?? actual?.ToJsonString() ?? "null",
            passed,
            passed ? null : $"{path}: erwartet {Show(expected)}, war {Show(actual)}");
    }

    private static AssertResult Operator(string path, string op, JsonNode? actual, JsonNode? operand)
    {
        var passed = true;
        string? message = null;

        switch (op)
        {
            case "equals":
                passed = JsonValues.Equal(actual, operand);
                break;

            case "notEquals":
                passed = !JsonValues.Equal(actual, operand);
                break;

            case "exists":
                passed = JsonValues.IsTruthy(operand) ? actual is not null : actual is null;
                break;

            case "notExists":
                passed = actual is null;
                break;

            case "notEmpty":
            {
                var empty = actual switch
                {
                    null => true,
                    JsonArray array => array.Count == 0,
                    JsonObject obj => obj.Count == 0,
                    _ => string.IsNullOrWhiteSpace(JsonValues.AsText(actual))
                };

                passed = JsonValues.IsTruthy(operand) ? !empty : empty;
                break;
            }

            case "contains":
                passed = Contains(actual, operand);
                break;

            case "notContains":
                passed = !Contains(actual, operand);
                break;

            case "matches":
            {
                var text = JsonValues.AsText(actual) ?? actual?.ToJsonString() ?? "";

                try
                {
                    passed = Regex.IsMatch(text, JsonValues.AsText(operand) ?? "", RegexOptions.IgnoreCase);
                }
                catch (ArgumentException ex)
                {
                    return new AssertResult(path, JsonValues.AsText(operand), text, false, $"{path}: Regex ungültig — {ex.Message}");
                }

                break;
            }

            case "length":
                passed = JsonValues.Equal(Length(actual), operand);
                break;

            case "count":
                passed = operand is JsonObject range
                    ? EvaluateCount(path, actual, range, out message)
                    : JsonValues.Equal(Length(actual), operand);
                break;

            case "every":
                // wird in EvaluateValue behandelt
                passed  = true;
                break;

            case "unordered":
            {
                var left  = (actual as JsonArray)?.ToList() ?? [actual];
                var right = (operand as JsonArray)?.ToList() ?? [operand];

                passed = left.Count == right.Count
                         && left.All(x => right.Any(y => JsonValues.Equal(x, y)))
                         && right.All(x => left.Any(y => JsonValues.Equal(x, y)));
                break;
            }

            default:
                passed  = false;
                message = $"{path}: Operator '{op}' ist unbekannt.";
                break;
        }

        return new AssertResult(
            path,
            $"{op} {Show(operand)}",
            Show(actual),
            passed,
            passed ? null : message ?? $"{path}: {op} nicht erfüllt (erwartet {Show(operand)}, war {Show(actual)})");
    }

    private static IEnumerable<AssertResult> Every(string path, JsonNode? actual, JsonNode? operand)
    {
        var items = actual as JsonArray ?? new JsonArray(actual?.DeepClone());

        for (var i = 0; i < items.Count; i++)
        {
            var outcomes = EvaluateValue($"{path}[{i}]", items[i], operand).ToList();

            if (outcomes.Count == 0 || outcomes.All(x => x.Passed))
                continue;

            foreach (var failing in outcomes.Where(x => !x.Passed))
                yield return failing;
        }
    }

    private static bool EvaluateCount(string path, JsonNode? actual, JsonObject range, out string? message)
    {
        message = null;

        var count = Length(actual)?.GetValue<long>() ?? 0;

        foreach (var (op, operand) in range)
        {
            var expected = operand is JsonValue value && value.TryGetValue<long>(out var number) ? number : 0;

            var ok = op switch
            {
                "gte" => count >= expected,
                "lte" => count <= expected,
                "gt" => count > expected,
                "lt" => count < expected,
                "eq" => count == expected,
                _ => false
            };

            if (!ok)
            {
                message = $"{path}: count {op} {expected} nicht erfüllt (war {count})";
                return false;
            }
        }

        return true;
    }

    private static bool Contains(JsonNode? actual, JsonNode? operand)
    {
        if (actual is JsonArray array)
            return array.Any(item => JsonValues.Equal(item, operand));

        if (actual is JsonObject obj && operand is not null)
            return obj.Any(x => JsonValues.Equal(x.Value, operand));

        var text = JsonValues.AsText(actual);

        return text is not null && text.Contains(JsonValues.AsText(operand) ?? "", StringComparison.OrdinalIgnoreCase);
    }

    private static JsonNode? Length(JsonNode? node) => node switch
    {
        JsonArray array => JsonValue.Create(array.Count),
        JsonObject obj => JsonValue.Create(obj.Count),
        null => null,
        _ => JsonValues.AsText(node) is { } text ? JsonValue.Create(text.Length) : null
    };

    private static string Show(JsonNode? node) => node switch
    {
        null => "null",
        JsonValue value when value.TryGetValue<string>(out var text) => $"\"{text}\"",
        JsonArray or JsonObject => node.ToJsonString(),
        _ => JsonValues.AsText(node) ?? node.ToJsonString()
    };
}
