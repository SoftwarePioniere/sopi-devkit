using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DevKit.Core.Configuration;
using DevKit.Core.OpenApi;

namespace DevKit.Core.Scenarios;

/// <summary>Ein Katalogeintrag — auch dann anzeigbar, wenn das Szenario fehlerhaft ist.</summary>
public sealed record ScenarioInfo(
    string Id,
    string Title,
    string? Description,
    IReadOnlyList<string> Tags,
    string File,
    string MandantMode,
    string? MandantId,
    IReadOnlyList<string> Users,
    int StepCount,
    JsonObject Params,
    string? Error);

/// <summary>Ein Punkt im Ausführungsplan: ein Schritt oder ein expandierter Block.</summary>
public sealed record PlanItem(
    string? Macro,
    SkipIfSpec? SkipIf,
    ScenarioStep? Step,
    IReadOnlyList<PlanItem> Children,
    JsonObject? BlockParams = null,
    IReadOnlyDictionary<string, JsonNode?>? Vars = null,
    SignalSpec? Signal = null);

/// <summary>
/// Lädt Szenarien und Blöcke aus <c>scenarios/</c> und expandiert <c>do:</c>-Referenzen zu einem
/// Plan. Der Katalog validiert <c>doc</c>/<c>op</c> beim Start eines Laufs (ADR 0005).
/// </summary>
public sealed class ScenarioCatalog(
    OperationIndex operations,
    IOptions<DevKitOptions> options,
    ILogger<ScenarioCatalog> logger)
{
    private const int MaxMacroDepth = 8;

    private sealed record BlockDefinition(
        IReadOnlyList<ScenarioStep> Steps,
        JsonObject Params,
        IReadOnlyDictionary<string, string> DataFiles);


    public string Directory => DevKitPaths.Resolve(options.Value.ScenariosDir, "scenarios");

    /// <summary>Repo-Root als zweite Pfadquelle für <c>data:</c> und <c>{{json:…}}</c> (ADR 0028).</summary>
    public string RepositoryRoot =>
        Path.GetDirectoryName(Directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        ?? Directory;

    /// <summary>Alle Szenarien mit Fehlern pro Datei, statt beim ersten kaputten YAML abzubrechen.</summary>
    public IReadOnlyList<(ScenarioInfo Info, Scenario? Scenario)> LoadAll()
    {
        var result = new List<(ScenarioInfo, Scenario?)>();

        if (!System.IO.Directory.Exists(Directory))
            return result;

        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "*.y*ml", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(Directory, file).Replace('\\', '/');

            if (relative.StartsWith('_') || relative.Contains("/_", StringComparison.Ordinal))
                continue;

            try
            {
                var scenario = Load(file, relative);
                result.Add((Info(scenario), scenario));
            }
            catch (Exception ex)
            {
                logger.LogWarning("Szenario {File} nicht ladbar: {Message}", relative, ex.Message);
                result.Add((BrokenInfo(relative, ex.Message), null));
            }
        }

        return result;
    }

    public Scenario Get(string id)
    {
        var hit = LoadAll().FirstOrDefault(x => string.Equals(x.Item1.Id, id, StringComparison.OrdinalIgnoreCase));

        if (hit.Item1 is null)
            throw new DevKitException($"Szenario '{id}' gibt es nicht.", 404);

        if (hit.Item2 is null)
            throw new DevKitException($"Szenario '{id}' ist fehlerhaft: {hit.Item1.Error}", 400);

        return hit.Item2;
    }

    public ScenarioInfo GetInfo(string id) => Get(id) is { } scenario ? Info(scenario) : throw new DevKitException($"Szenario '{id}' gibt es nicht.", 404);

    /// <summary>Expandiert <c>do:</c>-Blöcke und <c>forEach</c>; erkennt Zyklen und unbekannte Blöcke.</summary>
    public IReadOnlyList<PlanItem> BuildPlan(Scenario scenario)
    {
        var blocks = new Dictionary<string, BlockDefinition>(StringComparer.OrdinalIgnoreCase);
        var scope  = new VariableScope(Directory, RepositoryRoot);

        foreach (var (name, node) in scenario.Data)
            scope.SetData(name, node);

        return Expand(scenario.Steps, [], blocks, scope, null);
    }

    /// <summary>Standardwerte der Blöcke in die Variablen übernehmen — das Szenario gewinnt.</summary>
    public static void ApplyBlockDefaults(IEnumerable<PlanItem> plan, VariableScope scope)
    {
        foreach (var item in plan)
        {
            if (item.BlockParams is { Count: > 0 } defaults)
            {
                foreach (var (name, spec) in defaults)
                {
                    if (scope.TryGet("params." + name, out _))
                        continue;

                    var value = (spec as JsonObject)?["default"] ?? spec;

                    if (value is not null)
                        scope.Set("params." + name, value);
                }
            }

            ApplyBlockDefaults(item.Children, scope);
        }
    }

    /// <summary>Prüft alle <c>doc</c>/<c>op</c>-Referenzen eines Plans gegen die -v2-Dokumente.</summary>
    public async Task ValidateAsync(Scenario scenario, CancellationToken cancellationToken = default)
    {
        var plan    = BuildPlan(scenario);
        var missing = new List<string>();

        foreach (var item in Flatten(plan))
        {
            foreach (var (doc, op) in References(item))
            {
                try
                {
                    await operations.ResolveAsync(doc, op, cancellationToken);
                }
                catch (DevKitException ex)
                {
                    missing.Add($"{item.Macro ?? item.Step?.Name ?? "Schritt"}: {doc}.{op} — {ex.Message}");
                }
            }
        }

        if (missing.Count > 0)
            throw new DevKitException("Szenario verweist auf unbekannte Operationen:\n" + string.Join("\n", missing), 400);
    }

    private IReadOnlyList<PlanItem> Expand(
        IReadOnlyList<ScenarioStep> steps,
        List<string> stack,
        Dictionary<string, BlockDefinition> blocks,
        VariableScope scope,
        IReadOnlyDictionary<string, JsonNode?>? vars)
    {
        var items = new List<PlanItem>();

        foreach (var step in steps)
        {
            if (step.ForEach is { } forEach)
            {
                if (vars is not null)
                    throw new DevKitException($"{Describe(step)}: forEach darf nicht verschachtelt werden.", 400);

                var array = ResolveForEach(forEach, scope, Describe(step));

                for (var index = 0; index < array.Count; index++)
                {
                    var itemVars = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase)
                    {
                        [forEach.Item] = array[index]?.DeepClone(),
                        ["itemIndex"]  = JsonValue.Create(index)
                    };

                    var copy = step.CloneForEach(RenderName(step.Name, scope, itemVars));

                    if (string.IsNullOrWhiteSpace(copy.Do))
                    {
                        items.Add(new PlanItem(null, copy.SkipIf, copy, [], null, itemVars));
                        continue;
                    }

                    var blockName = copy.Do.Trim();
                    var block     = GetBlock(blockName, stack, blocks);
                    var children  = Expand(block.Steps, [.. stack, blockName], blocks, scope, itemVars);

                    items.Add(new PlanItem(blockName, copy.SkipIf, null, children, block.Params, itemVars, copy.Signal));
                }

                continue;
            }

            if (string.IsNullOrWhiteSpace(step.Do))
            {
                var resolved = vars is null ? step : step.CloneForEach(RenderName(step.Name, scope, vars));
                items.Add(new PlanItem(null, null, resolved, []));
                continue;
            }

            var name = step.Do.Trim();
            var blockDef = GetBlock(name, stack, blocks);
            var expanded = Expand(blockDef.Steps, [.. stack, name], blocks, scope, vars);

            items.Add(new PlanItem(name, step.SkipIf, null, expanded, blockDef.Params, null, step.Signal));
        }

        return items;
    }

    private BlockDefinition GetBlock(string name, List<string> stack, Dictionary<string, BlockDefinition> blocks)
    {
        if (stack.Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new DevKitException($"Block-Zyklus: {string.Join(" → ", stack)} → {name}", 400);

        if (stack.Count >= MaxMacroDepth)
            throw new DevKitException($"Block-Verschachtelung tiefer als {MaxMacroDepth}: {name}", 400);

        if (blocks.TryGetValue(name, out var block))
            return block;

        var file = Path.Combine(Directory, "_blocks", name + ".yaml");

        if (!File.Exists(file))
            throw new DevKitException($"Block '{name}' fehlt ({Path.GetRelativePath(Directory, file)}).", 400);

        var raw = YamlJson.ParseFile(file) as JsonObject
                  ?? throw new DevKitException($"Block '{name}' ist kein YAML-Objekt.", 400);

        block = new BlockDefinition(
            ScenarioParser.ParseSteps(raw, $"Block {name}"),
            raw["params"] as JsonObject ?? [],
            ScenarioParser.ParseData(raw["data"], $"Block {name}"));

        blocks[name] = block;
        return block;
    }

    /// <summary>
    /// Sammelt die <c>data:</c>-Deklarationen aller in <paramref name="steps"/> referenzierten Blöcke ein,
    /// rekursiv und mit derselben Tiefen- und Zyklusprüfung wie <see cref="Expand"/> (ADR 0035).
    /// </summary>
    private void CollectBlockData(
        IReadOnlyList<ScenarioStep> steps,
        List<string> stack,
        Dictionary<string, BlockDefinition> blocks,
        List<(string Name, string Path, string? Source)> declarations)
    {
        foreach (var step in steps)
        {
            if (string.IsNullOrWhiteSpace(step.Do))
                continue;

            var name  = step.Do.Trim();
            var block = GetBlock(name, stack, blocks);

            foreach (var (dataName, path) in block.DataFiles)
                declarations.Add((dataName, path, $"Block '{name}'"));

            CollectBlockData(block.Steps, [.. stack, name], blocks, declarations);
        }
    }

    /// <summary>
    /// Löst den <c>forEach</c>-Ausdruck gegen <c>data.*</c> auf; alles andere ist ein 400er.
    /// <c>except</c> filtert vor der Expansion (ADR 0035).
    /// </summary>
    private static JsonArray ResolveForEach(ForEachSpec spec, VariableScope scope, string where)
    {
        var match = Regex.Match(spec.In.Trim(), @"^\{\{\s*(?<name>[^{}]+?)\s*\}\}$");

        if (!match.Success)
            throw new DevKitException($"{where}: forEach braucht genau einen Platzhalter wie {{{{data.liste}}}}.", 400);

        var name = match.Groups["name"].Value.Trim();

        if (!name.StartsWith("data.", StringComparison.OrdinalIgnoreCase))
            throw new DevKitException($"{where}: forEach erlaubt nur data.*, nicht '{{{{{name}}}}}'.", 400);

        var node = scope.Resolve(name);

        if (node is not JsonArray array)
            throw new DevKitException($"{where}: forEach erwartet ein Array, '{{{{{name}}}}}' ist {TypeName(node)}.", 400);

        return spec.Except is { Count: > 0 } except ? Filter(array, except, where) : array;
    }

    /// <summary>Wendet <c>except</c> auf die Elemente an; ein Feld ohne jedes Vorkommen ist ein 400er.</summary>
    private static JsonArray Filter(
        JsonArray array,
        IReadOnlyDictionary<string, IReadOnlyList<string>> except,
        string where)
    {
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result  = new JsonArray();

        foreach (var element in array)
        {
            if (element is not JsonObject obj)
            {
                result.Add(element?.DeepClone());
                continue;
            }

            var excluded = false;

            foreach (var (field, values) in except)
            {
                if (!TryGetField(obj, field, out var value))
                    continue;

                present.Add(field);

                var text = JsonValues.AsText(value);

                if (text is not null && values.Any(x => string.Equals(x, text, StringComparison.OrdinalIgnoreCase)))
                    excluded = true;
            }

            if (!excluded)
                result.Add(obj.DeepClone());
        }

        var missing = except.Keys.Where(field => !present.Contains(field)).ToList();

        if (missing.Count > 0)
            throw new DevKitException(
                $"{where}: forEach.except nennt ein Feld, das in keinem Element vorkommt: "
                + string.Join(", ", missing.Select(field => $"'{field}'")) + ".",
                400);

        return result;
    }

    private static bool TryGetField(JsonObject obj, string field, out JsonNode? value)
    {
        var hit = obj.FirstOrDefault(x => string.Equals(x.Key, field, StringComparison.OrdinalIgnoreCase));

        value = hit.Value;
        return hit.Key is not null;
    }

    private static string? RenderName(
        string? name,
        VariableScope scope,
        IReadOnlyDictionary<string, JsonNode?> vars)
    {
        if (string.IsNullOrWhiteSpace(name) || !name.Contains("{{", StringComparison.Ordinal))
            return name;

        using var frame = scope.Push(vars);
        return scope.RenderText(name);
    }

    private static string Describe(ScenarioStep step) =>
        step.Name ?? step.Do ?? step.Op ?? "Schritt";

    private static string TypeName(JsonNode? node) => node switch
    {
        null       => "null",
        JsonArray  => "ein Array",
        JsonObject => "ein Objekt",
        _          => "ein Wert"
    };

    private static IEnumerable<PlanItem> Flatten(IEnumerable<PlanItem> items)
    {
        foreach (var item in items)
        {
            yield return item;

            foreach (var child in Flatten(item.Children))
                yield return child;
        }
    }

    private static IEnumerable<(string? Doc, string Op)> References(PlanItem item)
    {
        if (item.Step is { } step)
        {
            if (!string.IsNullOrWhiteSpace(step.Op))
                yield return (step.Doc, step.Op);

            if (step.Lookup is { Op: { } lookupOp })
                yield return (step.Lookup.Doc, lookupOp);

            if (item.SkipIf is { Op: { } skipOp })
                yield return (item.SkipIf.Doc, skipOp);

            foreach (var verify in step.Verify)
                if (!string.IsNullOrWhiteSpace(verify.Op))
                    yield return (verify.Doc, verify.Op);
        }

        if (item.SkipIf is { Op: { } macroSkipOp })
            yield return (item.SkipIf.Doc, macroSkipOp);
    }

    private Scenario Load(string file, string relative)
    {
        var raw = YamlJson.ParseFile(file) as JsonObject
                  ?? throw new DevKitException("Szenario ist kein YAML-Objekt.", 400);

        var id = relative[..^Path.GetExtension(relative).Length].Replace('/', '.');

        var scenario = ScenarioParser.Parse(raw, file, id);
        var source   = $"Szenario {Path.GetFileName(file)}";

        // Block-eigene `data:`-Quellen mitnehmen (ADR 0035): Auflösung, Konfliktprüfung und Laden
        // passieren beim Laden, damit Plan-Expansion und Lauf dieselben Daten sehen.
        var declarations = new List<(string Name, string Path, string? Source)>();
        var blocks       = new Dictionary<string, BlockDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, path) in scenario.DataFiles)
            declarations.Add((name, path, null));

        CollectBlockData(scenario.Steps, [], blocks, declarations);

        if (declarations.Count == 0)
            return scenario;

        var files   = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var origins = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, path, block) in declarations)
        {
            if (files.TryGetValue(name, out var existing))
            {
                if (!string.Equals(existing, path, StringComparison.Ordinal))
                {
                    throw new DevKitException(
                        $"Datenquelle '{name}' ist doppelt belegt: {block ?? source} nutzt '{path}', "
                        + $"{origins[name] ?? source} nutzt '{existing}'.",
                        400);
                }

                continue;
            }

            files[name]   = path;
            origins[name] = block;
        }

        var data = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, path) in files)
        {
            try
            {
                data[name] = ScenarioDataResolver.Load(path, Directory, RepositoryRoot);
            }
            catch (DevKitException ex) when (origins[name] is not null)
            {
                throw new DevKitException($"{origins[name]}: {ex.Message}", 400);
            }
        }

        return scenario.WithData(data, files);
    }

    private static ScenarioInfo Info(Scenario scenario) => new(
        scenario.Id,
        scenario.Title,
        scenario.Description,
        scenario.Tags,
        scenario.File,
        scenario.Mandant.Mode,
        scenario.Mandant.Id,
        scenario.Users,
        scenario.Steps.Count,
        scenario.Params,
        null);

    private static ScenarioInfo BrokenInfo(string file, string error) => new(
        file[..^Path.GetExtension(file).Length].Replace('/', '.'),
        file,
        null,
        [],
        file,
        "new",
        null,
        [],
        0,
        [],
        error);
}
