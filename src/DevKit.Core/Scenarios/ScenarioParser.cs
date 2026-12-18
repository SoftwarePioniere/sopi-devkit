using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DevKit.Core.Scenarios;

/// <summary>YAML-Objekt → <see cref="Scenario"/>. Unbekannte Felder sind Fehler, keine stillen Tippfehler.</summary>
public static class ScenarioParser
{
    private static readonly HashSet<string> knownScenarioKeys =
    [
        "id", "title", "description", "tags", "mandant", "users", "params", "data", "as", "steps"
    ];

    private static readonly HashSet<string> knownStepKeys =
    [
        "name", "do", "forEach", "signal", "lookup", "mail", "skipIf", "doc", "op", "path", "query",
        "headers", "body", "rawBody", "contentType", "expect", "save", "verify", "as", "when",
        "continueOnError"
    ];

    public static Scenario Parse(JsonObject raw, string file, string fallbackId)
    {
        foreach (var (key, _) in raw)
            if (!knownScenarioKeys.Contains(key))
                throw new DevKitException($"{Path.GetFileName(file)}: unbekanntes Feld '{key}'.", 400);

        var mandantNode = raw["mandant"] as JsonObject;

        var mandant = new MandantSpec
        {
            Mode = Text(mandantNode?["mode"]) ?? "new",
            Id   = Text(mandantNode?["id"])
        };

        if (mandant.Mode is not ("new" or "existing"))
            throw new DevKitException($"{Path.GetFileName(file)}: mandant.mode muss 'new' oder 'existing' sein.", 400);

        var title = Text(raw["title"]) ?? fallbackId;

        return new Scenario
        {
            Id          = Text(raw["id"]) ?? fallbackId,
            Title       = title,
            Description = Text(raw["description"]),
            Tags        = Texts(raw["tags"]),
            File        = file,
            Mandant     = mandant,
            Users       = Texts(raw["users"]),
            Params      = raw["params"] as JsonObject ?? [],
            DataFiles   = ParseData(raw["data"], Path.GetFileName(file)),
            DefaultUser = Text(raw["as"]),
            Steps       = ParseSteps(raw, Path.GetFileName(file)),
            Raw         = raw.ToJsonString(new JsonSerializerOptions { WriteIndented = true })
        };
    }

    /// <summary><c>data:</c> im Szenario-Kopf und in Blöcken (ADR 0028, ADR 0035).</summary>
    public static IReadOnlyDictionary<string, string> ParseData(JsonNode? node, string source)
    {
        if (node is null)
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (node is not JsonObject obj)
            throw new DevKitException($"{source}: 'data' muss eine Zuordnung Name → Pfad sein.", 400);

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, value) in obj)
        {
            if (value is not JsonValue jsonValue || !jsonValue.TryGetValue<string>(out var path)
                || string.IsNullOrWhiteSpace(path))
            {
                throw new DevKitException($"{source}: data.{name} braucht einen Pfad.", 400);
            }

            result[name] = path;
        }

        return result;
    }

    public static IReadOnlyList<ScenarioStep> ParseSteps(JsonObject raw, string source)
    {
        if (raw["steps"] is not JsonArray steps)
            return [];

        var result = new List<ScenarioStep>(steps.Count);

        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i] is not JsonObject node)
                throw new DevKitException($"{source}: Schritt {i + 1} ist kein Objekt.", 400);

            result.Add(ParseStep(node, $"{source} Schritt {i + 1}"));
        }

        return result;
    }

    public static ScenarioStep ParseStep(JsonObject raw, string where)
    {
        foreach (var (key, _) in raw)
            if (!knownStepKeys.Contains(key))
                throw new DevKitException($"{where}: unbekanntes Feld '{key}'.", 400);

        var step = new ScenarioStep
        {
            Name           = Text(raw["name"]),
            Do             = Text(raw["do"]),
            ForEach        = ParseForEach(raw["forEach"], where),
            Signal         = ParseSignal(raw["signal"], where),
            Lookup         = ParseLookup(raw["lookup"], where),
            Mail           = ParseMail(raw["mail"], where),
            SkipIf         = ParseSkipIf(raw["skipIf"], where),
            Doc            = Text(raw["doc"]),
            Op             = Text(raw["op"]),
            PathParams     = TextsMap(raw["path"]),
            Query          = TextsMap(raw["query"]),
            Headers        = TextsMap(raw["headers"]),
            Body           = raw["body"]?.DeepClone(),
            RawBody        = Text(raw["rawBody"]),
            ContentType    = Text(raw["contentType"]),
            Expect         = ParseExpect(raw["expect"], where),
            Save           = TextsMap(raw["save"]),
            Verify         = ParseVerify(raw["verify"], where),
            As             = Text(raw["as"]),
            When           = Text(raw["when"]),
            ContinueOnError = Flag(raw["continueOnError"])
        };

        if (step.Do is null && step.Lookup is null && step.Mail is null && step.Op is null)
            throw new DevKitException($"{where}: braucht 'do', 'lookup', 'mail' oder 'op'.", 400);

        if (step.Signal is not null && string.IsNullOrWhiteSpace(step.Do))
            throw new DevKitException($"{where}: 'signal' braucht einen 'do'-Block.", 400);

        // Ein mutierender Schritt ohne 'verify' ist ein Fehler; ein ausdrückliches `verify: []`
        // ist der bewusste Verzicht und bleibt erlaubt.
        if (step.Verify.Count == 0 && !raw.ContainsKey("verify") && IsMutating(step.Op))
            throw new DevKitException(
                $"{where}: mutierende Schritte brauchen 'verify' (Read-Model-Beweis, ADR 0001).", 400);

        return step;
    }

    private static ForEachSpec? ParseForEach(JsonNode? node, string where)
    {
        if (node is null)
            return null;

        if (node is JsonValue value && value.TryGetValue<string>(out var expr))
        {
            if (string.IsNullOrWhiteSpace(expr))
                throw new DevKitException($"{where}: 'forEach' ist leer.", 400);

            return new ForEachSpec { In = expr };
        }

        if (node is JsonObject obj)
        {
            foreach (var (key, _) in obj)
                if (key is not ("in" or "item" or "except"))
                    throw new DevKitException($"{where}: unbekanntes forEach-Feld '{key}'.", 400);

            var inExpr = Text(obj["in"]);

            if (string.IsNullOrWhiteSpace(inExpr))
                throw new DevKitException($"{where}: 'forEach' braucht 'in'.", 400);

            var item = Text(obj["item"]);

            return new ForEachSpec
            {
                In     = inExpr,
                Item   = string.IsNullOrWhiteSpace(item) ? "item" : item.Trim(),
                Except = ParseExcept(obj["except"], where)
            };
        }

        throw new DevKitException($"{where}: 'forEach' muss ein Ausdruck oder {{ in, item }} sein.", 400);
    }

    /// <summary>Ausschluss am <c>forEach</c>: <c>Feld → [Werte]</c> (ADR 0035).</summary>
    private static IReadOnlyDictionary<string, IReadOnlyList<string>>? ParseExcept(JsonNode? node, string where)
    {
        if (node is null)
            return null;

        if (node is not JsonObject obj)
            throw new DevKitException($"{where}: 'forEach.except' muss eine Zuordnung Feld → Werte sein.", 400);

        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (field, value) in obj)
        {
            if (string.IsNullOrWhiteSpace(field))
                throw new DevKitException($"{where}: 'forEach.except' braucht Feldnamen.", 400);

            result[field.Trim()] = Texts(value);
        }

        return result;
    }

    private static SignalSpec? ParseSignal(JsonNode? node, string where)
    {
        if (node is null)
            return null;

        if (node is not JsonObject obj)
            throw new DevKitException($"{where}: 'signal' muss ein Objekt sein.", 400);

        var expect = ParseSignalExpect(obj["expect"], where);
        var absent = ParseSignalExpect(obj["absent"], where);

        if (expect is null && absent is null)
            throw new DevKitException($"{where}: 'signal' braucht 'expect' oder 'absent'.", 400);

        return new SignalSpec
        {
            Rooms  = Texts(obj["rooms"]),
            On     = Texts(obj["on"]),
            Expect = expect,
            Absent = absent,
            Wait   = ParseWait(obj["wait"], where)
        };
    }

    private static SignalExpect? ParseSignalExpect(JsonNode? node, string where)
    {
        if (node is null)
            return null;

        if (node is not JsonObject obj)
            throw new DevKitException($"{where}: 'signal.expect'/'signal.absent' muss ein Objekt sein.", 400);

        return new SignalExpect
        {
            Room   = Text(obj["room"]),
            On     = Text(obj["on"]),
            Type   = Text(obj["type"]),
            Count  = Int(obj["count"], 1),
            Assert = obj["assert"] as JsonObject
        };
    }

    private static MailSpec? ParseMail(JsonNode? node, string where)
    {
        if (node is null)
            return null;

        if (node is not JsonObject obj)
            throw new DevKitException($"{where}: 'mail' muss ein Objekt sein.", 400);

        return new MailSpec
        {
            To     = Text(obj["to"]),
            Subject = Text(obj["subject"]),
            Count  = Int(obj["count"], 1),
            Absent = Flag(obj["absent"]),
            Save   = TextsMap(obj["save"]),
            Wait   = ParseWait(obj["wait"], where)
        };
    }

    private static LookupSpec? ParseLookup(JsonNode? node, string where)
    {
        if (node is null)
            return null;

        if (node is not JsonObject obj)
            throw new DevKitException($"{where}: 'lookup' muss ein Objekt sein.", 400);

        return new LookupSpec
        {
            Doc        = Text(obj["doc"]),
            Op         = Text(obj["op"]),
            PathParams = TextsMap(obj["path"]),
            Query      = TextsMap(obj["query"]),
            Where      = obj["where"] as JsonObject,
            Save       = TextsMap(obj["save"]),
            Required   = Flag(obj["required"])
        };
    }

    private static SkipIfSpec? ParseSkipIf(JsonNode? node, string where)    {
        if (node is null)
            return null;

        if (node is not JsonObject obj || Text(obj["op"]) is null)
            throw new DevKitException($"{where}: 'skipIf' braucht 'doc' + 'op'.", 400);

        return new SkipIfSpec
        {
            Doc        = Text(obj["doc"]),
            Op         = Text(obj["op"]),
            PathParams = TextsMap(obj["path"]),
            Query      = TextsMap(obj["query"]),
            Where      = obj["where"] as JsonObject
        };
    }

    private static ExpectSpec? ParseExpect(JsonNode? node, string where)
    {
        if (node is null)
            return null;

        if (node is not JsonObject obj)
            throw new DevKitException($"{where}: 'expect' muss ein Objekt sein.", 400);

        var status = obj["status"] switch
        {
            null => [],
            JsonArray array => array.Select(Status).ToList(),
            var other => [Status(other)]
        };

        return new ExpectSpec { Status = status, Headers = TextsMap(obj["headers"]) };
    }

    private static IReadOnlyList<VerifySpec> ParseVerify(JsonNode? node, string where)
    {
        if (node is null)
            return [];

        var list = node as JsonArray ?? throw new DevKitException($"{where}: 'verify' muss eine Liste sein.", 400);
        var result = new List<VerifySpec>(list.Count);

        foreach (var entry in list)
        {
            if (entry is not JsonObject obj)
                throw new DevKitException($"{where}: verify-Eintrag ist kein Objekt.", 400);

            if (Text(obj["op"]) is null)
                throw new DevKitException($"{where}: verify braucht 'op' (und i. d. R. 'doc').", 400);

            result.Add(new VerifySpec
            {
                Doc    = Text(obj["doc"]),
                Op     = Text(obj["op"]),
                Args   = TextsMap(obj["args"]),
                Query  = TextsMap(obj["query"]),
                Where  = obj["where"] as JsonObject,
                Assert = obj["assert"] as JsonObject,
                Absent = Flag(obj["absent"]),
                Wait   = ParseWait(obj["wait"], where)
            });
        }

        return result;
    }

    private static WaitSpec? ParseWait(JsonNode? node, string where)
    {
        if (node is null)
            return null;

        if (node is not JsonObject obj)
            throw new DevKitException($"{where}: 'wait' muss ein Objekt sein.", 400);

        return new WaitSpec
        {
            Until    = Text(obj["until"]) ?? "pass",
            Timeout  = ParseDuration(Text(obj["timeout"]), TimeSpan.FromSeconds(10), where),
            Interval = ParseDuration(Text(obj["interval"]), TimeSpan.FromMilliseconds(250), where)
        };
    }

    /// <summary><c>15s</c>, <c>300ms</c>, <c>2m</c>, <c>1h</c> — auch <c>00:00:15</c>.</summary>
    public static TimeSpan ParseDuration(string? value, TimeSpan fallback, string where)
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;

        var match = Regex.Match(value.Trim(), @"^(?<value>\d+(\.\d+)?)(?<unit>ms|s|m|h|d)?$", RegexOptions.IgnoreCase);

        if (!match.Success)
        {
            if (TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var parsed))
                return parsed;

            throw new DevKitException($"{where}: '{value}' ist keine Dauer (z. B. 15s, 300ms, 2m).", 400);
        }

        var number = double.Parse(match.Groups["value"].Value, CultureInfo.InvariantCulture);

        return match.Groups["unit"].Value.ToLowerInvariant() switch
        {
            "ms" => TimeSpan.FromMilliseconds(number),
            "s" or "" => TimeSpan.FromSeconds(number),
            "m" => TimeSpan.FromMinutes(number),
            "h" => TimeSpan.FromHours(number),
            "d" => TimeSpan.FromDays(number),
            _ => throw new DevKitException($"{where}: '{value}' ist keine Dauer.", 400)
        };
    }

    private static int Status(JsonNode? node) =>
        Int(node, -1) is var status and >= 0
            ? status
            : throw new DevKitException("expect.status muss eine Zahl oder Liste sein.", 400);

    /// <summary>YAML liefert ganze Zahlen als long — hier zentral auf int bringen.</summary>
    private static int Int(JsonNode? node, int fallback) => node switch
    {
        null => fallback,
        JsonValue value when value.TryGetValue<long>(out var number) => (int)number,
        JsonValue value when value.TryGetValue<int>(out var number) => number,
        JsonValue value when value.TryGetValue<string>(out var text) && int.TryParse(text, out var parsed) => parsed,
        _ => fallback
    };

    private static bool Flag(JsonNode? node) => node switch
    {
        null => false,
        JsonValue value when value.TryGetValue<bool>(out var flag) => flag,
        JsonValue value when value.TryGetValue<long>(out var number) => number != 0,
        JsonValue value when value.TryGetValue<string>(out var text) => bool.TryParse(text, out var parsed) && parsed,
        _ => false
    };

    private static bool IsMutating(string? op)
    {
        if (string.IsNullOrWhiteSpace(op))
            return false;

        return op.StartsWith("Post", StringComparison.OrdinalIgnoreCase)
               || op.StartsWith("Put", StringComparison.OrdinalIgnoreCase)
               || op.StartsWith("Patch", StringComparison.OrdinalIgnoreCase)
               || op.StartsWith("Delete", StringComparison.OrdinalIgnoreCase);
    }

    private static string? Text(JsonNode? node) => node switch
    {
        null => null,
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        _ => JsonValues.AsText(node)
    };

    private static IReadOnlyList<string> Texts(JsonNode? node) => node switch
    {
        null => [],
        JsonArray array => array.Select(Text).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToList(),
        _ => Text(node) is { } single ? [single] : []
    };

    private static Dictionary<string, string>? TextsMap(JsonNode? node)
    {
        if (node is not JsonObject obj)
            return null;

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, value) in obj)
            result[key] = Text(value) ?? "";

        return result;
    }
}
