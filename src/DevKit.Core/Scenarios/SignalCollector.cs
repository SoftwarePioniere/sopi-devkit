using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR.Client;

namespace DevKit.Core.Scenarios;

/// <summary>
/// Eine SignalR-Verbindung für einen <c>signal:</c>-Schritt (ADR 0029). Sie sammelt nur Nachrichten
/// seit dem Verbindungsaufbau; Collector-Historie fließt nicht ein. Die Verbindung gehört zum Lauf
/// und wird am Blockende geschlossen.
/// </summary>
public sealed class SignalCollector : IAsyncDisposable
{
    private readonly ConcurrentQueue<SignalReport> received = new();
    private readonly HubConnection connection;

    private SignalCollector(HubConnection connection) => this.connection = connection;

    /// <summary>Alle seit dem Verbindungsaufbau empfangenen Signale (Snapshot).</summary>
    public IReadOnlyList<SignalReport> Received => received.ToArray();

    /// <summary>
    /// Baut die Verbindung auf, abonniert <c>Message</c>, <c>Notitfy</c> und je Room×<c>on</c> das
    /// Event <c>{room}-{on}</c>, ruft <c>RegisterMandant</c> und <c>JoinRoom</c> auf.
    /// </summary>
    public static async Task<SignalCollector> ConnectAsync(
        string url,
        string accessToken,
        IReadOnlyList<string> rooms,
        IReadOnlyList<string> events,
        string mandant,
        CancellationToken cancellationToken)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(url, options => options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken))
            .Build();

        var collector = new SignalCollector(connection);

        // Direkte Nachrichten: Hub-Methode Message (Strings) und Notitfy (Benachrichtigungen).
        connection.On<JsonElement>("Message", payload => collector.Add(null, null, "Message", ToNode(payload)));
        connection.On<JsonElement>("Notitfy", payload => collector.Add(null, null, "Notitfy", ToNode(payload)));

        foreach (var room in rooms)
        {
            foreach (var on in events)
            {
                var eventName = $"{room}-{on}";
                connection.On<JsonElement>(eventName, payload => collector.Add(room, on, eventName, ToNode(payload)));
            }
        }

        try
        {
            await connection.StartAsync(cancellationToken);
            await connection.InvokeAsync("RegisterMandant", mandant, cancellationToken);

            foreach (var room in rooms)
                await connection.InvokeAsync("JoinRoom", mandant, room, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await connection.DisposeAsync();
            throw new DevKitException(
                $"SignalR-Verbindung zu {url} fehlgeschlagen: {ex.Message}. "
                + "Läuft die API und ist StartWebSockets=true?", 502);
        }

        return collector;
    }

    private void Add(string? room, string? on, string method, JsonNode? payload) =>
        received.Enqueue(new SignalReport
        {
            ReceivedAt = DateTimeOffset.UtcNow,
            Room       = room,
            On         = on,
            Method     = method,
            Payload    = payload
        });

    private static JsonNode? ToNode(JsonElement element) =>
        element.ValueKind == JsonValueKind.Null ? null : JsonNode.Parse(element.GetRawText());

    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
