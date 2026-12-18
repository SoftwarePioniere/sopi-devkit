using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using DevKit.Core.Configuration;

namespace DevKit.Core.Mailpit;

/// <summary>Eine Mail in der Übersicht (Mailpit hat mehr Felder — die UI bekommt trotzdem das Roh-JSON).</summary>
public sealed record MailSummary(
    string Id,
    string Subject,
    string From,
    string To,
    DateTimeOffset? Created,
    long Size,
    int Attachments,
    string? Snippet);

/// <summary>
/// Zugriff auf Mailpit (SMTP-Falle, ADR 0006). Die Workbench proxyt die API, damit die SPA
/// keine zweite Origin braucht und Szenarien später dieselben Endpunkte nutzen können.
/// </summary>
public sealed class MailpitClient(IHttpClientFactory httpClientFactory, IOptions<DevKitOptions> options)
{
    public const string ClientName = "devkit-mailpit";

    private string BaseUrl => options.Value.MailpitUrl.TrimEnd('/');

    /// <summary>Mailpit-UI für den Browser — öffentliche URL, falls konfiguriert (ADR 0024 Punkt 6).</summary>
    public string UiUrl => options.Value.EffectiveMailpitPublicUrl;

    /// <summary>Roh-Antwort von <c>/api/v1/messages</c>, optional auf Empfänger gefiltert.</summary>
    public async Task<JsonObject> ListAsync(string? to = null, int limit = 50, CancellationToken cancellationToken = default)
    {
        using var client = httpClientFactory.CreateClient(ClientName);

        JsonObject? payload;

        try
        {
            payload = await client.GetFromJsonAsync<JsonObject>(
                $"{BaseUrl}/api/v1/messages?limit={Math.Clamp(limit, 1, 500)}",
                cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new DevKitException($"Mailpit nicht erreichbar ({BaseUrl}): {ex.Message}", 503, ex);
        }

        var result = new JsonObject
        {
            ["uiUrl"]   = UiUrl,
            ["total"]   = payload?["total"]?.DeepClone(),
            ["unread"]  = payload?["unread"]?.DeepClone(),
            ["count"]   = payload?["count"]?.DeepClone()
        };

        var messages = new JsonArray();

        if (payload?["messages"] is JsonArray all)
        {
            foreach (var message in all)
            {
                if (message is not JsonObject m)
                    continue;

                if (!string.IsNullOrWhiteSpace(to) && !MatchesRecipient(m, to))
                    continue;

                messages.Add(m.DeepClone());
            }
        }

        result["messages"] = messages;

        return result;
    }

    /// <summary>Eine Nachricht inklusive HTML/Text (<c>/api/v1/message/{id}</c>).</summary>
    public async Task<JsonNode> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        using var client = httpClientFactory.CreateClient(ClientName);

        try
        {
            var payload = await client.GetFromJsonAsync<JsonNode>(
                $"{BaseUrl}/api/v1/message/{Uri.EscapeDataString(id)}",
                cancellationToken);

            return payload ?? throw new DevKitException($"Mail '{id}' hat keine Daten.", 404);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new DevKitException($"Mail '{id}' gibt es nicht.", 404, ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new DevKitException($"Mailpit nicht erreichbar ({BaseUrl}): {ex.Message}", 503, ex);
        }
    }

    /// <summary>Leert die Mailbox — praktisch, weil Szenarien dieselben Betreffzeilen erzeugen.</summary>
    public async Task DeleteAllAsync(CancellationToken cancellationToken = default)
    {
        using var client   = httpClientFactory.CreateClient(ClientName);
        using var response = await client.DeleteAsync($"{BaseUrl}/api/v1/messages", cancellationToken);

        response.EnsureSuccessStatusCode();
    }

    private static bool MatchesRecipient(JsonObject message, string to)
    {
        if (message["To"] is not JsonArray recipients)
            return false;

        return recipients
            .OfType<JsonObject>()
            .Any(r => (r["Address"]?.ToString() ?? "").Contains(to, StringComparison.OrdinalIgnoreCase));
    }
}
