using System.Net;
using Microsoft.Extensions.Options;
using DevKit.Core.Calls;
using DevKit.Core.Configuration;
using DevKit.Core.OpenApi;

namespace DevKit.Core.Notifications;

/// <summary>
/// Liest die JSON-Debug-Ansichten der API (<c>?format=json</c>, ADR 0021) und gibt sie
/// <b>unverändert</b> zurück: keine Feldumbenennung, keine Normalisierung, kein Token.
/// Die Routen sind <c>AllowAnonymous</c>, deshalb läuft der Zugriff nicht über
/// <see cref="ApiCallService"/> und schreibt auch nicht in die Call-History.
/// </summary>
public sealed class NotificationsClient(
    IHttpClientFactory httpClientFactory,
    IOptions<DevKitOptions> options,
    DevKitConfig config)
{
    private string ApiUrl => options.Value.ApiUrl.TrimEnd('/');

    /// <summary>WebSocket-Nachrichten und Room-Nachrichten der API als JSON-Text.</summary>
    public Task<string> GetWebSocketsAsync(CancellationToken cancellationToken = default) =>
        GetAsync(Require(config.Api.WebsocketsPath, "api.websocketsPath"), "websockets", "die WebSocket-Debug-Ansicht", cancellationToken);

    /// <summary>Push-Benachrichtigungen und Sender-/App-Filter-Entscheidungen als JSON-Text.</summary>
    public Task<string> GetPushAsync(CancellationToken cancellationToken = default) =>
        GetAsync(Require(config.Api.PushNotificationsPath, "api.pushNotificationsPath"), "pushnotifications", "die Push-Debug-Ansicht", cancellationToken);

    private static string Require(string? path, string configKey) =>
        !string.IsNullOrWhiteSpace(path)
            ? path.TrimStart('/')
            : throw new DevKitException($"devkit.yaml: {configKey} ist nicht gesetzt — Signal-Ansichten aus.", 404);

    private async Task<string> GetAsync(string path, string label, string startSwitch, CancellationToken cancellationToken)
    {
        // Derselbe API-Client wie der Doc-Client: gleiche Basis-URL, gleicher 120-s-Timeout.
        using var client = httpClientFactory.CreateClient(DocStore.ClientName);

        try
        {
            using var response = await client.GetAsync(path + "?format=json", cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new DevKitException(
                    $"Die API kennt /{path.Split('?')[0]} nicht — ist {startSwitch} dort aktiv?",
                    404);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new DevKitException(
                    $"{label}: API antwortet HTTP {(int)response.StatusCode} ({ApiUrl}/{path})",
                    (int)response.StatusCode == 404 ? 404 : 502);
            }

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new DevKitException($"{label} nicht erreichbar ({ApiUrl}/{path}): {ex.Message}", 503, ex);
        }
    }
}
