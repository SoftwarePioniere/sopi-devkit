using DevKit.Core.Notifications;

namespace DevKit.Host.Endpoints;

/// <summary>
/// Durchreicher auf die JSON-Debug-Ansichten der API (ADR 0021). Bewusst ohne
/// <see cref="DevKit.Core.Calls.ApiCallService"/>: die Routen sind <c>AllowAnonymous</c>, und das
/// Polling der SPA (alle 3 s) soll die Call-History nicht füllen.
/// </summary>
public static class NotificationEndpoints
{
    public static WebApplication MapNotificationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/notifications").WithTags("devkit");

        group.MapGet("/websockets", async (NotificationsClient notifications, CancellationToken ct) =>
                Results.Text(await notifications.GetWebSocketsAsync(ct), "application/json"))
            .WithName("DevKitNotificationsWebSockets");

        group.MapGet("/push", async (NotificationsClient notifications, CancellationToken ct) =>
                Results.Text(await notifications.GetPushAsync(ct), "application/json"))
            .WithName("DevKitNotificationsPush");

        return app;
    }
}
