using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DevKit.Core.Configuration;

namespace DevKit.Core.Users;

/// <summary>Ein Eintrag aus <c>users/dev-users.json</c> — dieselbe Quelle wie der Dev-Auth der API (ADR 0007).</summary>
public sealed record DevUser(
    string Key,
    string Mail,
    string Name,
    bool SystemAdmin,
    string? VornameOverride = null,
    string? NachnameOverride = null)
{
    /// <summary>Bevorzugt <c>vorname</c> aus dem Katalog; sonst aus <c>name</c> abgeleitet.</summary>
    public string Vorname =>
        !string.IsNullOrWhiteSpace(VornameOverride)
            ? VornameOverride!
            : Name.Contains(' ') ? Name[..Name.LastIndexOf(' ')] : Name;

    /// <summary>Bevorzugt <c>nachname</c> aus dem Katalog; sonst aus <c>name</c> abgeleitet.</summary>
    public string Nachname =>
        !string.IsNullOrWhiteSpace(NachnameOverride)
            ? NachnameOverride!
            : Name.Contains(' ') ? Name[(Name.LastIndexOf(' ') + 1)..] : "";
}

/// <summary>
/// Liest den Benutzerkatalog des Repos. Szenarien bekommen daraus Variablen wie
/// <c>{{users.TimoTechner.mail}}</c> — Katalog und Szenario-Seed können so nicht auseinanderlaufen.
/// </summary>
public sealed class DevUserCatalog(IOptions<DevKitOptions> options, ILogger<DevUserCatalog> logger)
{
    private readonly Lock _sync = new();

    private IReadOnlyList<DevUser>? _users;
    private DateTime _loadedAt;
    private DateTime _fileStamp;

    public string File => DevKitPaths.Resolve(options.Value.UsersFile, "users/dev-users.json");

    public IReadOnlyList<DevUser> All()
    {
        lock (_sync)
        {
            var stamp = System.IO.File.Exists(File) ? System.IO.File.GetLastWriteTimeUtc(File) : DateTime.MinValue;

            if (_users is not null && stamp == _fileStamp && DateTime.UtcNow - _loadedAt < TimeSpan.FromMinutes(5))
                return _users;

            _users     = Load();
            _fileStamp = stamp;
            _loadedAt  = DateTime.UtcNow;

            return _users;
        }
    }

    public DevUser? Find(string keyOrMail) => All().FirstOrDefault(user =>
        string.Equals(user.Key, keyOrMail, StringComparison.OrdinalIgnoreCase)
        || string.Equals(user.Mail, keyOrMail, StringComparison.OrdinalIgnoreCase));

    private IReadOnlyList<DevUser> Load()
    {
        try
        {
            if (!System.IO.File.Exists(File))
            {
                logger.LogWarning("Benutzerkatalog fehlt: {File}", File);
                return [];
            }

            var root = JsonNode.Parse(System.IO.File.ReadAllText(File)) as JsonObject;

            if (root?["users"] is not JsonArray users)
                return [];

            return users
                .OfType<JsonObject>()
                .Select(u => new DevUser(
                    u["key"]?.ToString() ?? "",
                    u["mail"]?.ToString() ?? "",
                    u["name"]?.ToString() ?? "",
                    u["systemAdmin"]?.GetValue<bool>() ?? false,
                    u["vorname"]?.ToString(),
                    u["nachname"]?.ToString()))
                .Where(u => !string.IsNullOrWhiteSpace(u.Key))
                .ToList();
        }
        catch (Exception ex)
        {
            logger.LogWarning("Benutzerkatalog nicht lesbar ({File}): {Message}", File, ex.Message);
            return [];
        }
    }
}
