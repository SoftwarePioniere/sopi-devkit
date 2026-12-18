using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DevKit.Core.Scenarios;

/// <summary>
/// Variablen eines Laufs: <c>run.*</c>, <c>mandant</c>, <c>params.*</c> und alles aus <c>save</c>.
/// Dazu die dynamischen Werte <c>now[±Ns|m|h|d]</c>, <c>uuid</c> und <c>file:pfad</c>.
/// </summary>
public sealed class VariableScope
{
    private static readonly Regex Placeholder = new(@"\{\{\s*(?<name>[^{}]+?)\s*\}\}", RegexOptions.Compiled);
    private static readonly Regex NowPattern = new(@"^now(?:(?<sign>[+-])(?<value>\d+)(?<unit>ms|s|m|h|d)?)?$", RegexOptions.Compiled);
    private static readonly Regex SinglePlaceholder = new(@"^\{\{\s*(?<name>[^{}]+?)\s*\}\}$", RegexOptions.Compiled);

    private readonly string baseDirectory;
    private readonly string repositoryRoot;
    private readonly Dictionary<string, JsonNode?> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, JsonNode?> _data = new(StringComparer.OrdinalIgnoreCase);

    public VariableScope(string baseDirectory, string? repositoryRoot = null)
    {
        this.baseDirectory = baseDirectory;
        this.repositoryRoot = string.IsNullOrWhiteSpace(repositoryRoot)
            ? Path.GetDirectoryName(baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
              ?? baseDirectory
            : repositoryRoot;
    }

    public IReadOnlyDictionary<string, JsonNode?> Values => _values;

    public void Set(string name, JsonNode? value) => _values[name] = value?.DeepClone();

    public void SetText(string name, string? value) => _values[name] = value is null ? null : JsonValue.Create(value);

    /// <summary>Registriert eine Datenquelle aus <c>data:</c> (ADR 0028).</summary>
    public void SetData(string name, JsonNode? node) => _data[name] = node?.DeepClone();

    public bool TryGet(string name, out JsonNode? value) => _values.TryGetValue(name.Trim(), out value);

    /// <summary>Löst einen Platzhalter-Ausdruck auf (ohne <c>{{…}}</c>); für Plan-Expansion.</summary>
    public JsonNode? Resolve(string name) => LookupNode(name);

    /// <summary>Entfernt eine Variable; für das Zurücksetzen von <c>forEach</c>-Kopien.</summary>
    public bool Remove(string name) => _values.Remove(name.Trim());

    /// <summary>
    /// Setzt Variablen für einen <c>forEach</c>-Eintrag und stellt beim Freigeben den vorherigen
    /// Zustand wieder her (inklusive „war nicht gesetzt").
    /// </summary>
    public IDisposable? Push(IReadOnlyDictionary<string, JsonNode?>? vars)
    {
        if (vars is null || vars.Count == 0)
            return null;

        var frame = new ScopeFrame(this);

        foreach (var (name, value) in vars)
        {
            frame.Save(name);
            Set(name, value);
        }

        return frame;
    }

    private sealed class ScopeFrame(VariableScope scope) : IDisposable
    {
        private readonly List<(string Name, bool Existed, JsonNode? Value)> saved = [];

        public void Save(string name)
        {
            var existed = scope.TryGet(name, out var value);
            saved.Add((name, existed, value?.DeepClone()));
        }

        public void Dispose()
        {
            foreach (var (name, existed, value) in saved)
            {
                if (existed)
                    scope.Set(name, value);
                else
                    scope.Remove(name);
            }

            saved.Clear();
        }
    }

    /// <summary>Rendert alle Strings in einem JSON-Wert; Objekt-Schlüssel bleiben unverändert.</summary>
    public JsonNode? Render(JsonNode? node)
    {
        switch (node)
        {
            case null:
                return null;

            case JsonObject obj:
            {
                var result = new JsonObject();

                foreach (var (key, value) in obj)
                    result[RenderKey(key)] = Render(value);

                return result;
            }

            case JsonArray array:
                return new JsonArray(array.Select(Render).ToArray());

            case JsonValue value when value.TryGetValue<string>(out var text):
                return RenderValue(text);

            default:
                return node.DeepClone();
        }
    }

    /// <summary>Rendert einen Text und liefert immer einen String (Query, Pfad, Header).</summary>
    public string RenderText(string text)
    {
        var rendered = RenderValue(text);

        return JsonValues.AsText(rendered) ?? "";
    }

    /// <summary>Alle Platzhalter in einem Dictionary; Werte bleiben Text.</summary>
    public Dictionary<string, string>? RenderMap(Dictionary<string, string>? map)
    {
        if (map is null)
            return null;

        return map.ToDictionary(x => x.Key, x => RenderText(x.Value), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Ist der ganze Wert genau ein Platzhalter, bleibt der Typ erhalten (Zahl, Bool, Objekt) —
    /// nötig für Felder wie <c>veranstaltungstyp: "{{params.typ}}"</c>. In gemischtem Text wird interpoliert.
    /// </summary>
    private JsonNode? RenderValue(string text)
    {
        var single = SinglePlaceholder.Match(text);

        if (single.Success)
            return LookupNode(single.Groups["name"].Value);

        if (!text.Contains("{{", StringComparison.Ordinal))
            return JsonValue.Create(text);

        var builder = new StringBuilder(text.Length);
        var position = 0;

        foreach (Match match in Placeholder.Matches(text))
        {
            builder.Append(text, position, match.Index - position);
            builder.Append(JsonValues.AsText(LookupNode(match.Groups["name"].Value)) ?? "");
            position = match.Index + match.Length;
        }

        builder.Append(text, position, text.Length - position);
        return JsonValue.Create(builder.ToString());
    }

    private JsonNode? LookupNode(string rawName)
    {
        var name = rawName.Trim();

        // Datenquellen sind reserviert und gewinnen vor file:/now/uuid (ADR 0028).
        if (name.Equals("data", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("data.", StringComparison.OrdinalIgnoreCase))
        {
            return ResolveData(name);
        }

        if (name.StartsWith("json:", StringComparison.OrdinalIgnoreCase))
            return ScenarioDataResolver.Load(name[5..].Trim(), baseDirectory, repositoryRoot);

        if (name.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            return JsonValue.Create(ReadFile(name[5..]));

        var now = NowPattern.Match(name);

        if (now.Success)
        {
            var time = DateTimeOffset.UtcNow;

            if (now.Groups["value"].Success)
            {
                var offset = ScenarioParser.ParseDuration(
                    now.Groups["value"].Value + now.Groups["unit"].Value,
                    TimeSpan.Zero,
                    "now");

                time = now.Groups["sign"].Value == "-" ? time.Subtract(offset) : time.Add(offset);
            }

            return JsonValue.Create(time.ToString("O", CultureInfo.InvariantCulture));
        }

        if (name.Equals("uuid", StringComparison.OrdinalIgnoreCase))
            return JsonValue.Create(Guid.NewGuid().ToString());

        if (TryGet(name, out var value))
            return value?.DeepClone();

        if (TryResolvePath(name, out var nested))
            return nested?.DeepClone();

        throw new DevKitException($"Unbekannte Variable '{{{{{name}}}}}'.", 400);
    }

    /// <summary><c>data.name</c> oder <c>data.name.pfad</c>; unbekannte Namen sind Fehler.</summary>
    private JsonNode? ResolveData(string name)
    {
        if (name.Equals("data", StringComparison.OrdinalIgnoreCase))
        {
            var root = new JsonObject();

            foreach (var (key, value) in _data)
                root[key] = value?.DeepClone();

            return root;
        }

        var rest  = name[5..];
        var split = rest.IndexOf('.');
        var source = split < 0 ? rest : rest[..split];
        var path   = split < 0 ? "" : rest[(split + 1)..];

        if (!_data.TryGetValue(source, out var node))
            throw new DevKitException($"Unbekannte Datenquelle '{{{{data.{source}}}}}'.", 400);

        if (path.Length == 0)
            return node?.DeepClone();

        if (!TryResolvePath(node, path, out var hit))
            throw new DevKitException($"Datenpfad '{{{{data.{rest}}}}}' trifft nicht.", 400);

        return hit?.DeepClone();
    }

    /// <summary>
    /// <c>users.TimoTechner.mail</c> löst auch dann auf, wenn nur <c>users.TimoTechner</c> als Objekt gesetzt ist.
    /// Direkt gesetzte Namen (z. B. <c>params.fbId</c>) gewinnen immer. Numerische Segmente indexieren Arrays.
    /// </summary>
    private bool TryResolvePath(string name, out JsonNode? value)
    {
        value = null;

        var segments = name.Split('.');

        if (segments.Length < 2 || !TryGet(segments[0], out var current))
            return false;

        return TryResolvePath(current, segments[1..], out value);
    }

    /// <summary>Punktpfad über Objekte und Arrays; <c>0</c> ist ein Array-Index.</summary>
    private static bool TryResolvePath(JsonNode? node, string path, out JsonNode? value)
    {
        value = null;

        if (string.IsNullOrWhiteSpace(path))
        {
            value = node;
            return true;
        }

        return TryResolvePath(node, path.Split('.'), out value);
    }

    private static bool TryResolvePath(JsonNode? node, IReadOnlyList<string> segments, out JsonNode? value)
    {
        value = null;
        var current = node;

        foreach (var segment in segments)
        {
            switch (current)
            {
                case JsonObject obj:
                {
                    var hit = obj.FirstOrDefault(x =>
                        string.Equals(x.Key, segment, StringComparison.OrdinalIgnoreCase));

                    if (hit.Key is null)
                        return false;

                    current = hit.Value;
                    break;
                }

                case JsonArray array when int.TryParse(segment, out var index)
                                         && index >= 0
                                         && index < array.Count:
                    current = array[index];
                    break;

                default:
                    return false;
            }
        }

        value = current;
        return true;
    }

    /// <summary>Dateiinhalt als Base64 (Uploads in JSON-Bodies).</summary>
    private string ReadFile(string path)
    {
        var resolved = Path.IsPathRooted(path)
            ? path
            : Path.GetFullPath(Path.Combine(baseDirectory, path));

        if (!File.Exists(resolved))
            throw new DevKitException($"Datei für {{{{file:{path}}}}} gibt es nicht ({resolved}).", 400);

        return Convert.ToBase64String(File.ReadAllBytes(resolved));
    }

    private string RenderKey(string key) => key.Contains("{{", StringComparison.Ordinal) ? RenderText(key) : key;
}
