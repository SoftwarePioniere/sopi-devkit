using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DevKit.Core.Scenarios;

/// <summary>Vergleich und Darstellung von JSON-Werten, wie sie Asserts und Variablen brauchen.</summary>
public static class JsonValues
{
    private static readonly Regex NumberPattern = new(@"^-?\d+(\.\d+)?([eE][+-]?\d+)?$", RegexOptions.Compiled);

    /// <summary>
    /// Gleichheit mit Blick auf das, was in YAML und JSON gemeinsam vorkommt: Zahlen werden
    /// numerisch verglichen (1 = 1.0), alles andere strukturell.
    /// </summary>
    public static bool Equal(JsonNode? left, JsonNode? right)
    {
        if (left is null || right is null)
            return left is null && right is null;

        if (left is JsonValue leftValue && right is JsonValue rightValue)
        {
            var leftNumber = AsNumber(leftValue);
            var rightNumber = AsNumber(rightValue);

            if (leftNumber is not null && rightNumber is not null)
                return leftNumber.Value == rightNumber.Value;

            if (leftNumber is not null || rightNumber is not null)
                return false;

            return string.Equals(AsText(left), AsText(right), StringComparison.Ordinal);
        }

        return JsonNode.DeepEquals(left, right);
    }

    /// <summary>Textform für Report und Anzeige: Strings ohne Anführungszeichen, Zahlen kanonisch.</summary>
    public static string? AsText(JsonNode? node) => node switch
    {
        null => null,
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        JsonValue value when value.TryGetValue<bool>(out var flag) => flag ? "true" : "false",
        JsonValue value when value.TryGetValue<long>(out var number) => number.ToString(CultureInfo.InvariantCulture),
        JsonValue value when value.TryGetValue<int>(out var number) => number.ToString(CultureInfo.InvariantCulture),
        JsonValue value when value.TryGetValue<double>(out var number) => number.ToString(CultureInfo.InvariantCulture),
        JsonValue value when value.TryGetValue<decimal>(out var number) => number.ToString(CultureInfo.InvariantCulture),
        _ => node.ToJsonString()
    };

    public static bool IsTruthy(JsonNode? node) => node switch
    {
        null => false,
        JsonValue value when value.TryGetValue<bool>(out var flag) => flag,
        JsonValue value when value.TryGetValue<string>(out var text) => !string.IsNullOrWhiteSpace(text) && !text.Equals("false", StringComparison.OrdinalIgnoreCase),
        JsonValue value when value.TryGetValue<long>(out var number) => number != 0,
        JsonValue value when value.TryGetValue<double>(out var number) => number != 0,
        _ => true
    };

    private static decimal? AsNumber(JsonValue value)
    {
        if (value.TryGetValue<long>(out var integer))
            return integer;

        if (value.TryGetValue<int>(out var small))
            return small;

        if (value.TryGetValue<double>(out var real))
            return (decimal)real;

        if (value.TryGetValue<decimal>(out var exact))
            return exact;

        return null;
    }

    /// <summary>Für <c>matches</c>: Zahl/String direkt, alles andere als JSON.</summary>
    public static bool LooksNumeric(string text) => NumberPattern.IsMatch(text);
}
