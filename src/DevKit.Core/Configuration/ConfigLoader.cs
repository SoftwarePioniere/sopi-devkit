using System.Text.RegularExpressions;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace DevKit.Core.Configuration;

/// <summary>Fehler und Warnungen aus <see cref="ConfigLoader"/> (für <c>devkit config validate</c>).</summary>
public sealed record ConfigIssue(ConfigSeverity Severity, string Code, string Path, string Message);

public enum ConfigSeverity
{
    Error,
    Warning,
}

/// <summary>
/// Lädt <c>devkit.yaml</c> (ADR 0002): Datei finden, <c>${VAR}</c>-/«${VAR:-default}»-Interpolation,
/// strikte Deserialisierung (unbekannte Schlüssel sind Fehler) und semantische Prüfung.
/// </summary>
public static partial class ConfigLoader
{
    public static string FindConfigFile(string? startDirectory)
    {
        var dir = new DirectoryInfo(startDirectory ?? Directory.GetCurrentDirectory());
        for (; dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, DevKitConfig.FileName);
            if (File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException(
            $"Kein {DevKitConfig.FileName} gefunden (Start: {dir?.FullName ?? startDirectory}). " +
            "In ein Config-Repo wechseln oder --config <pfad> setzen.");
    }

    public static DevKitConfig LoadFile(string path)
    {
        var raw = File.ReadAllText(path);
        var yaml = InterpolateEnvironment(raw);

        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties() // unbekannte Schlüssel prüft Validate gegen das erlaubte Vokabular
            .Build();

        var config = deserializer.Deserialize<DevKitConfig>(yaml)
                     ?? throw new InvalidDataException($"{path}: leere Datei");

        config.ConfigRoot = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
        config.ConfigPath = Path.GetFullPath(path);
        return config;
    }

    /// <summary>Finden, laden und prüfen — wirft bei ungültiger Config.</summary>
    public static DevKitConfig Load(string? startDirectory)
    {
        var path = FindConfigFile(startDirectory);
        var config = LoadFile(path);
        var issues = Validate(config);
        var errors = issues.Where(i => i.Severity == ConfigSeverity.Error).ToList();
        if (errors.Count > 0)
        {
            throw new InvalidDataException(
                $"{path} ist ungültig:\n" + string.Join("\n", errors.Select(e => $"  [{e.Code}] {e.Path}: {e.Message}")));
        }

        return config;
    }

    public static IReadOnlyList<ConfigIssue> Validate(DevKitConfig config)
    {
        var issues = new List<ConfigIssue>();

        void Add(ConfigSeverity severity, string code, string path, string message) =>
            issues.Add(new ConfigIssue(severity, code, path, message));

        if (config.Schema != DevKitConfig.CurrentSchema)
            Add(ConfigSeverity.Error, "schema", "schema",
                $"Schema {config.Schema} nicht unterstützt (Tool kennt {DevKitConfig.CurrentSchema}).");

        if (string.IsNullOrWhiteSpace(config.Project.Name))
            Add(ConfigSeverity.Error, "project.name", "project.name", "Pflichtfeld.");

        if (!IsAbsoluteHttp(config.Api.BaseUrl))
            Add(ConfigSeverity.Error, "api.baseUrl", "api.baseUrl", $"Keine absolute http(s)-URL: {config.Api.BaseUrl}");

        if (config.Api.Headers.Any(h => string.IsNullOrWhiteSpace(h.Key) || string.IsNullOrWhiteSpace(h.Value)))
            Add(ConfigSeverity.Error, "api.headers", "api.headers", "Header brauchen Name und Wert.");

        foreach (var (name, url) in config.Features.Links)
        {
            if (!IsAbsoluteHttp(url))
                Add(ConfigSeverity.Error, "features.links", $"features.links.{name}", $"Keine absolute http(s)-URL: {url}");
        }

        if (config.Auth.Provider is not ("dev-endpoint" or "none"))
            Add(ConfigSeverity.Error, "auth.provider", "auth.provider",
                $"'{config.Auth.Provider}' unbekannt (erlaubt: dev-endpoint, none).");

        if (config.Auth.Provider == "dev-endpoint")
        {
            if (string.IsNullOrWhiteSpace(config.Auth.UsersUrl))
                Add(ConfigSeverity.Error, "auth.usersUrl", "auth.usersUrl", "Pflicht bei provider dev-endpoint.");
            if (string.IsNullOrWhiteSpace(config.Auth.TokenUrl))
                Add(ConfigSeverity.Error, "auth.tokenUrl", "auth.tokenUrl", "Pflicht bei provider dev-endpoint.");
        }

        ValidateUsersFile(config, Add);

        var seenHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < config.Context.Count; i++)
        {
            var slot = config.Context[i];
            var prefix = $"context[{i}]";
            if (string.IsNullOrWhiteSpace(slot.Name))
                Add(ConfigSeverity.Error, "context.name", prefix + ".name", "Pflichtfeld.");
            else if (!seenNames.Add(slot.Name))
                Add(ConfigSeverity.Error, "context.name", prefix + ".name", $"Duplizierter Slot '{slot.Name}'.");

            if (!string.IsNullOrWhiteSpace(slot.Header) && !seenHeaders.Add(slot.Header))
                Add(ConfigSeverity.Error, "context.header", prefix + ".header", $"Header '{slot.Header}' schon belegt.");

            ValidateSlotSource(slot.Source, prefix + ".source", Add);
            if (slot.Fallback is not null)
                ValidateSlotSource(slot.Fallback, prefix + ".fallback", Add);
        }

        if (!Directory.Exists(config.Resolve(config.Scenarios.Path)))
            Add(ConfigSeverity.Error, "scenarios.path", "scenarios.path",
                $"Verzeichnis existiert nicht relativ zu devkit.yaml: {config.Scenarios.Path}");

        if (config.Compose.Files.Count == 0)
            Add(ConfigSeverity.Warning, "compose.files", "compose.files",
                "Keine Compose-Dateien — up/down/nuke haben nichts zu tun.");
        for (var i = 0; i < config.Compose.Files.Count; i++)
        {
            if (!File.Exists(config.Resolve(config.Compose.Files[i])))
                Add(ConfigSeverity.Error, "compose.files", $"compose.files[{i}]",
                    $"Datei existiert nicht: {config.Compose.Files[i]}");
        }

        foreach (var (name, command) in config.Compose.Commands)
        {
            foreach (var need in command.Needs)
            {
                if (!config.Compose.Commands.ContainsKey(need))
                    Add(ConfigSeverity.Error, "compose.commands.needs", $"compose.commands.{name}.needs",
                        $"'{need}' ist kein definierter Compose-Command.");
            }
        }

        if (ComposePlanner.TryFindCycle(config, out var cycle))
            Add(ConfigSeverity.Error, "compose.commands.needs", "compose.commands",
                $"needs-Zyklus: {string.Join(" → ", cycle)}.");

        var seenRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < config.Roles.Count; i++)
        {
            var role = config.Roles[i];
            var prefix = $"roles[{i}]";

            if (string.IsNullOrWhiteSpace(role.Name))
                Add(ConfigSeverity.Error, "roles.name", prefix + ".name", "Pflichtfeld.");
            else if (!seenRoles.Add(role.Name))
                Add(ConfigSeverity.Error, "roles.name", prefix + ".name", $"Duplizierte Rolle '{role.Name}'.");

            if (role.Compose.Count == 0 && string.IsNullOrWhiteSpace(role.Open) && string.IsNullOrWhiteSpace(role.Scenario))
                Add(ConfigSeverity.Warning, "roles", prefix, "Rolle startet nichts (kein compose/open/scenario).");

            foreach (var command in role.Compose)
            {
                if (!config.Compose.Commands.ContainsKey(command))
                    Add(ConfigSeverity.Error, "roles.compose", $"{prefix}.compose",
                        $"'{command}' ist kein definierter Compose-Command.");
            }

            if (role.Open is not null and not "workbench")
                Add(ConfigSeverity.Error, "roles.open", prefix + ".open",
                    $"'{role.Open}' unbekannt (v0 kennt nur: workbench).");
        }

        if (config.Ports.Host is < 1 or > 65535)
            Add(ConfigSeverity.Error, "ports.host", "ports.host", $"Ungültiger Port: {config.Ports.Host}");

        if (!string.IsNullOrWhiteSpace(config.Project.ComposeProject)
            && !ComposeProjectRegex().IsMatch(config.Project.ComposeProject))
            Add(ConfigSeverity.Error, "project.composeProject", "project.composeProject",
                "Nur Kleinbuchstaben, Ziffern, Punkt, Unter- und Bindestriche (Compose-Projektname).");

        return issues;
    }

    private static void ValidateSlotSource(
        SlotSourceSection source,
        string prefix,
        Action<ConfigSeverity, string, string, string> add)
    {
        var hasDocOp = !string.IsNullOrWhiteSpace(source.Doc) || !string.IsNullOrWhiteSpace(source.Op);
        var hasUrl = !string.IsNullOrWhiteSpace(source.Url);

        if (hasDocOp && !string.IsNullOrWhiteSpace(source.Doc) && string.IsNullOrWhiteSpace(source.Op))
            add(ConfigSeverity.Error, "context.source", prefix + ".op", "doc ohne op.");
        if (string.IsNullOrWhiteSpace(source.Doc) && !string.IsNullOrWhiteSpace(source.Op))
            add(ConfigSeverity.Error, "context.source", prefix + ".doc", "op ohne doc.");
        if (hasDocOp && hasUrl)
            add(ConfigSeverity.Error, "context.source", prefix, "genau eines von doc+op oder url setzen.");
        if (!hasDocOp && !hasUrl)
            add(ConfigSeverity.Error, "context.source", prefix, "quelle fehlt: doc+op oder url.");
        if (hasUrl && !IsAbsoluteHttp(source.Url!) && !source.Url!.StartsWith('/'))
            add(ConfigSeverity.Error, "context.source", prefix + ".url", $"Keine URL oder Pfad: {source.Url}");
        if (string.IsNullOrWhiteSpace(source.Items) || string.IsNullOrWhiteSpace(source.Label)
            || string.IsNullOrWhiteSpace(source.Value))
            add(ConfigSeverity.Error, "context.source", prefix, "items/label/value sind Pflicht.");
    }

    private static void ValidateUsersFile(
        DevKitConfig config,
        Action<ConfigSeverity, string, string, string> add)
    {
        if (string.IsNullOrWhiteSpace(config.Auth.UsersFile))
            return;

        var path = config.Resolve(config.Auth.UsersFile);
        if (!File.Exists(path))
        {
            add(ConfigSeverity.Error, "auth.usersFile", "auth.usersFile", $"Datei existiert nicht: {config.Auth.UsersFile}");
            return;
        }

        List<string> keys;
        try
        {
            keys = DevUserCatalogFile.ReadKeys(path);
        }
        catch (Exception ex)
        {
            add(ConfigSeverity.Error, "auth.usersFile", "auth.usersFile", $"Katalog unlesbar: {ex.Message}");
            return;
        }

        if (keys.Count == 0)
            add(ConfigSeverity.Warning, "auth.usersFile", "auth.usersFile", "Katalog ist leer.");

        if (!string.IsNullOrWhiteSpace(config.Auth.DefaultUser) && !keys.Contains(config.Auth.DefaultUser))
            add(ConfigSeverity.Error, "auth.defaultUser", "auth.defaultUser",
                $"'{config.Auth.DefaultUser}' nicht im Katalog ({keys.Count} Benutzer).");

        foreach (var slot in config.Context)
        {
            foreach (var user in new[] { slot.Source.As, slot.Fallback?.As })
            {
                if (!string.IsNullOrWhiteSpace(user) && !keys.Contains(user))
                    add(ConfigSeverity.Warning, "context.source.as", $"context.{slot.Name}",
                        $"'{user}' nicht im Benutzerkatalog — nur prüfbar, wenn die API denselben Katalog nutzt.");
            }
        }
    }

    /// <summary>Ersetzt <c>${VAR}</c> und <c>${VAR:-default}</c> aus der Umgebung.</summary>
    internal static string InterpolateEnvironment(string raw) =>
        EnvPlaceholderRegex().Replace(raw, match =>
        {
            var name = match.Groups["var"].Value;
            var value = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrEmpty(value))
                return value;
            return match.Groups["default"].Success ? match.Groups["default"].Value : match.Value;
        });

    private static bool IsAbsoluteHttp(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    [GeneratedRegex(@"\$\{(?<var>[A-Za-z_][A-Za-z0-9_]*)(?::-([^}]*))?\}")]
    private static partial Regex EnvPlaceholderRegex();

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]*$")]
    private static partial Regex ComposeProjectRegex();
}
