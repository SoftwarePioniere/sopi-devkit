using System.Collections.Concurrent;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using DevKit.Core.Configuration;

namespace DevKit.Core.Auth;

/// <summary>Ein Standard-Benutzer aus <c>users/dev-users.json</c> (Quelle: API, ADR 0007).</summary>
public sealed record DevUser(string Key, string Mail, string? Name, bool SystemAdmin);

/// <summary>Ein ausgestelltes Dev-Token.</summary>
public sealed record DevToken(
    string User,
    string AccessToken,
    DateTimeOffset ExpiresAt,
    string Sub,
    string? Name,
    bool SystemAdmin);

/// <summary>
/// Holt Token von der Projekt-API (<c>auth.tokenUrl</c> aus devkit.yaml) und hält sie im Speicher,
/// bis kurz vor Ablauf. Die SPA sieht die Tokens nie direkt — nur der Host spricht mit der API.
/// </summary>
public sealed class DevTokenService(IHttpClientFactory httpClientFactory, IOptions<DevKitOptions> options)
{
    private static readonly TimeSpan EarlyRefresh = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<string, DevToken> _cache = new(StringComparer.OrdinalIgnoreCase);

    private string ApiUrl => options.Value.ApiUrl.TrimEnd('/');

    public async Task<IReadOnlyList<DevUser>> GetUsersAsync(CancellationToken cancellationToken = default)
    {
        RequireProvider();

        using var client = httpClientFactory.CreateClient("devkit-api");

        try
        {
            var users = await client.GetFromJsonAsync<List<DevUser>>($"{ApiUrl}{options.Value.UsersUrl}", cancellationToken);

            return users ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new DevKitException(
                $"Benutzer-Katalog nicht ladbar ({ApiUrl}{options.Value.UsersUrl}): {ex.Message}. "
                + "Läuft die API, und ist auth.usersUrl in devkit.yaml richtig?",
                503,
                ex);
        }
    }

    public async Task<DevToken> GetTokenAsync(
        string user,
        bool refresh = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(user))
            throw new DevKitException("user fehlt — auth.defaultUser setzen oder Benutzer wählen.", 400);

        RequireProvider();

        if (!refresh && _cache.TryGetValue(user, out var cached) && cached.ExpiresAt - EarlyRefresh > DateTimeOffset.UtcNow)
            return cached;

        using var client = httpClientFactory.CreateClient("devkit-api");

        HttpResponseMessage response;
        try
        {
            response = await client.PostAsJsonAsync($"{ApiUrl}{options.Value.TokenUrl}", new { user }, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new DevKitException($"API nicht erreichbar ({ApiUrl}): {ex.Message}", 503, ex);
        }

        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new DevKitException(
                $"Token für '{user}' abgelehnt ({(int)response.StatusCode}): {Truncate(detail)}",
                response.StatusCode == System.Net.HttpStatusCode.NotFound ? 404 : 400);
        }

        var payload = await response.Content.ReadFromJsonAsync<DevTokenPayload>(cancellationToken: cancellationToken)
                      ?? throw new DevKitException($"Token-Antwort für '{user}' war leer.", 502);

        var token = new DevToken(
            user,
            payload.AccessToken,
            payload.ExpiresAt,
            payload.Sub,
            payload.Name,
            payload.SystemAdmin);

        _cache[user] = token;

        return token;
    }

    private void RequireProvider()
    {
        if (options.Value.AuthProvider == "none")
            throw new DevKitException("auth.provider ist 'none' — dieser Projektkontext stellt keine Token bereit.", 400);
    }

    public void Invalidate(string? user = null)
    {
        if (string.IsNullOrWhiteSpace(user))
            _cache.Clear();
        else
            _cache.TryRemove(user, out _);
    }

    private static string Truncate(string value) => value.Length <= 300 ? value : value[..300] + "…";

    private sealed record DevTokenPayload(
        string AccessToken,
        DateTimeOffset ExpiresAt,
        string Sub,
        string? Mail,
        string? Name,
        bool SystemAdmin);
}
