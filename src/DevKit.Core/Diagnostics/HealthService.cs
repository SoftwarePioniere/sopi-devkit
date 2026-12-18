using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using DevKit.Core.Auth;

using DevKit.Core.Calls;
using DevKit.Core.Configuration;
using DevKit.Core.Mailpit;
using DevKit.Core.OpenApi;
using DevKit.Core.Users;

namespace DevKit.Core.Diagnostics;

/// <summary>Ein einzelner Check der Stack-Diagnose; <c>off</c> = laut Config nicht aktiv.</summary>
public sealed record HealthCheck(string Name, string Status, string? Detail, double DurationMs)
{
    public bool IsOk => Status is "ok" or "warn" or "off";
}

/// <summary>Antwort von <c>GET /api/health</c> — die Ampel in der Kontext-Leiste.</summary>
public sealed record HealthReport(
    DateTimeOffset CheckedAt,
    bool Ok,
    IReadOnlyList<HealthCheck> Checks,
    Dictionary<string, string> Links,
    string ApiUrl,
    string ClientVersion);

/// <summary>
/// Prüft, was <c>devkit.yaml</c> verspricht: API, Docs, Mailpit (falls Feature), Doc-Cache und
/// Login-Abgleich (falls Feature) — dieselben Fragen wie <c>devkit doctor</c>.
/// </summary>
public sealed class HealthService(
    IHttpClientFactory httpClientFactory,
    DocStore docStore,
    MailpitClient mailpit,
    ApiCallService calls,
    WorkbenchSession session,
    DevUserCatalog catalog,
    DevKitConfig config,
    IOptions<DevKitOptions> options)
{
    private string ApiUrl => options.Value.ApiUrl.TrimEnd('/');

    /// <summary>API-Adresse für Browser-Links (Swagger, Host-Panel), ADR 0024 Punkt 6.</summary>
    private string ApiPublicUrl => options.Value.EffectiveApiPublicUrl;

    public async Task<HealthReport> GetAsync(CancellationToken cancellationToken = default)
    {
        var checks = new List<HealthCheck>();

        checks.Add(await CheckAsync("api", async ct =>
        {
            using var client = httpClientFactory.CreateClient(DocStore.ClientName);

            if (options.Value.AuthProvider == "dev-endpoint" && !string.IsNullOrWhiteSpace(options.Value.UsersUrl))
            {
                var users = await client.GetStringAsync($"{ApiUrl}{options.Value.UsersUrl}", ct);
                var count = JsonDocument.Parse(users).RootElement.GetArrayLength();
                return ($"antwortet, {count} Benutzer im Katalog", "ok");
            }

            using var response = await client.GetAsync($"{ApiUrl}{options.Value.ApiHealthPath}", ct);
            response.EnsureSuccessStatusCode();
            return ($"antwortet (HTTP {(int)response.StatusCode} auf {options.Value.ApiHealthPath})", "ok");
        }, cancellationToken));

        checks.Add(await CheckAsync("openapi", async ct =>
        {
            using var client = httpClientFactory.CreateClient(DocStore.ClientName);
            var index = options.Value.OpenApiIndexUrl;
            var json = await client.GetStringAsync($"{ApiUrl}{index}", ct);
            var all  = JsonDocument.Parse(json).RootElement.EnumerateArray().Select(x => x.GetString() ?? "").ToList();
            var suffix = options.Value.OpenApiSuffix;
            var matched = all.Where(x => DocName.IsV2(x, suffix)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            var detail = $"{matched} × {suffix} ({all.Count} Einträge in {index})";
            return (detail, matched > 0 ? "ok" : "warn");
        }, cancellationToken));

        checks.Add(await CheckAsync("mailpit", async ct =>
        {
            if (string.IsNullOrWhiteSpace(options.Value.MailpitUrl))
                return ("Feature nicht konfiguriert (features.mailpit)", "off");

            var messages = await mailpit.ListAsync(limit: 1, cancellationToken: ct);
            var total    = messages["total"]?.ToString() ?? "0";
            return ($"{mailpit.UiUrl}, {total} Mails", "ok");
        }, cancellationToken));

        checks.Add(await CheckAsync("doc-cache", async ct =>
        {
            var docs = await docStore.ListAsync(ct);
            var cached = docs.Count(x => x.Cached);
            return ($"{cached}/{docs.Count} Dokumente lokal", cached == docs.Count ? "ok" : "warn");
        }, cancellationToken));

        checks.Add(await CheckAsync("logins", CheckLoginsAsync, cancellationToken));

        // Dienste-Links kommen aus devkit.yaml (features.links); erreichbar → ok, sonst warn.
        // Nie fail, damit optionale Dienste den Offline-Standard nicht rot machen.
        var serviceLinks = config.Features.Links;
        checks.AddRange(await Task.WhenAll(serviceLinks.Select(x => CheckUiAsync(x.Key, x.Value, cancellationToken))));

        var links = new Dictionary<string, string>
        {
            ["api"] = ApiPublicUrl,
        };
        if (!string.IsNullOrWhiteSpace(options.Value.MailpitUrl))
            links["mailpit"] = mailpit.UiUrl;
        foreach (var (name, url) in serviceLinks)
            links[name] = url.TrimEnd('/');

        return new HealthReport(
            DateTimeOffset.UtcNow,
            checks.All(x => x.IsOk),
            checks,
            links,
            ApiPublicUrl,
            options.Value.ClientVersion);
    }

    /// <summary>Kurzer HTTP-Probe für eine Observability-UI; Fehler sind <c>warn</c>, nie <c>fail</c>.</summary>
    private async Task<HealthCheck> CheckUiAsync(string name, string url, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            using var client = httpClientFactory.CreateClient(DocStore.ClientName);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(500));
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            stopwatch.Stop();
            return new HealthCheck(name, "ok", $"{url} (HTTP {(int)response.StatusCode})",
                Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1));
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return new HealthCheck(name, "warn", $"{url} ({ex.Message})",
                Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1));
        }
    }

    /// <summary>Maximal so viele fehlende Katalog-Keys nennt das Detail; der Rest wird gezählt.</summary>
    private const int MaxLoginKeysInDetail = 10;

    /// <summary>
    /// Vergleicht den Benutzerkatalog mit den Logins im aktuellen Kontext — nur wenn
    /// <c>features.loginCheck</c> definiert ist (orga: benutzerverwaltung.GetBenutzerListeAdmin2).
    /// Rein lesend; fehlende Logins sind <c>warn</c>, kein <c>fail</c>.
    /// </summary>
    private async Task<(string? Detail, string Status)> CheckLoginsAsync(CancellationToken cancellationToken)
    {
        var check = config.Features.LoginCheck;

        if (check is null)
            return ("Feature nicht konfiguriert (features.loginCheck)", "off");

        var users = catalog.All();

        if (users.Count == 0)
            return ($"Katalog {options.Value.UsersFile ?? "usersFile"} fehlt oder ist leer", "warn");

        var slotValue = session.Current.Mandant;

        if (string.IsNullOrWhiteSpace(slotValue))
            return ($"{users.Count} Katalog-Benutzer, kein Kontext gesetzt — nicht prüfbar", "warn");

        ApiCallResult result;

        try
        {
            result = await calls.ExecuteAsync(new ApiCallRequest
            {
                Doc         = check.Doc,
                OperationId = check.Op,
                Method      = "GET",
                User        = string.IsNullOrWhiteSpace(check.As) ? options.Value.DefaultUser : check.As,
                Mandant     = slotValue,
                System      = true
            }, cancellationToken);
        }
        catch (DevKitException ex)
        {
            return ($"{check.Doc}.{check.Op} ({slotValue}) → {ex.Message}", "warn");
        }

        if (!result.IsSuccess)
            return ($"{check.Doc}.{check.Op} ({slotValue}) → {Describe(result)}", "warn");

        var logins = ParseLogins(result.ResponseBody, check);
        var missing = users
            .Where(user => !((logins.TryGetValue(user.Key, out var byKey) && byKey)
                             || (logins.TryGetValue(user.Mail, out var byMail) && byMail)))
            .Select(user => user.Key)
            .ToList();

        if (missing.Count == 0)
            return ($"alle {users.Count} Katalog-Benutzer mit Login ({slotValue})", "ok");

        var keys = string.Join(", ", missing.Take(MaxLoginKeysInDetail));
        var more = missing.Count > MaxLoginKeysInDetail ? $" (+{missing.Count - MaxLoginKeysInDetail} weitere)" : "";

        return ($"{missing.Count} von {users.Count} Katalog-Benutzern ohne Login ({slotValue}): {keys}{more}", "warn");
    }

    /// <summary>Map von konfigurierten Id-/Mail-Feldern auf das Login-Boolean-Feld.</summary>
    private static Dictionary<string, bool> ParseLogins(string? responseBody, LoginCheckSection check)
    {
        var logins = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        if (JsonNode.Parse(responseBody ?? "[]") is not JsonArray entries)
            return logins;

        foreach (var entry in entries.OfType<JsonObject>())
        {
            var hasLogin = entry[check.LoginField] is JsonValue value
                           && value.TryGetValue<bool>(out var flag)
                           && flag;

            var id   = entry[check.IdField]?.ToString();
            var mail = check.MailField is null ? null : entry[check.MailField]?.ToString();

            if (!string.IsNullOrWhiteSpace(id))
                logins[id] = hasLogin;

            if (!string.IsNullOrWhiteSpace(mail))
                logins[mail!] = hasLogin;
        }

        return logins;
    }

    private static string Describe(ApiCallResult result) =>
        result.Status == 0
            ? result.Error ?? "keine Antwort"
            : $"HTTP {result.Status}";

    private static async Task<HealthCheck> CheckAsync(
        string name,
        Func<CancellationToken, Task<(string? Detail, string Status)>> probe,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));

            var (detail, status) = await probe(timeout.Token);
            stopwatch.Stop();

            return new HealthCheck(name, status, detail, Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            return new HealthCheck(name, "fail", ex.Message, Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1));
        }
    }
}
