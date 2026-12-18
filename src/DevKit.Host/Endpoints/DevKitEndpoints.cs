using DevKit.Core.Auth;
using DevKit.Core.Configuration;
using DevKit.Core.Context;
using DevKit.Core.Diagnostics;

namespace DevKit.Host.Endpoints;

/// <summary>Anfrage für ein Dev-Token aus der Workbench.</summary>
public sealed record TokenRequest(string? User, string? Mandant, bool Refresh = false);

/// <summary>Antwort auf <c>POST /api/token</c> — Token selbst bleibt im Host.</summary>
public sealed record TokenResponse(
    string User,
    string Sub,
    string? Name,
    bool SystemAdmin,
    DateTimeOffset ExpiresAt,
    WorkbenchContext Context);

/// <summary>Kontext setzen (Benutzer und/oder Mandant).</summary>
public sealed record ContextRequest(string? User, string? Mandant);

/// <summary>Diagnose, Benutzer, Token und Mandanten — die Kontext-Leiste der SPA.</summary>
public static class DevKitEndpoints
{
    public static WebApplication MapDevKitEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api").WithTags("devkit");

        group.MapGet("/health", (HealthService health, CancellationToken ct) => health.GetAsync(ct))
            .WithName("DevKitHealth");

        group.MapGet("/users", async (DevTokenService tokens, WorkbenchSession session, CancellationToken ct) =>
            {
                var users = await tokens.GetUsersAsync(ct);
                var ctx   = session.Current;

                return Results.Ok(new { context = ctx, users });
            })
            .WithName("DevKitUsers");

        group.MapGet("/context", (WorkbenchSession session) => Results.Ok(session.Current))
            .WithName("DevKitGetContext");

        group.MapPut("/context", (ContextRequest request, WorkbenchSession session) =>
                Results.Ok(session.Set(request.User, request.Mandant)))
            .WithName("DevKitSetContext");

        group.MapPost("/token", async (
                TokenRequest? request,
                DevTokenService tokens,
                WorkbenchSession session,
                CancellationToken ct) =>
            {
                var ctx   = session.Set(request?.User, request?.Mandant);
                var token = await tokens.GetTokenAsync(ctx.User, request?.Refresh ?? false, ct);

                return Results.Ok(new TokenResponse(
                    token.User,
                    token.Sub,
                    token.Name,
                    token.SystemAdmin,
                    token.ExpiresAt,
                    ctx));
            })
            .WithName("DevKitToken");

        group.MapGet("/slots", (DevKitConfig config) => Results.Ok(new
            {
                primary = config.Context.Count > 0 ? config.Context[0].Name : null,
                slots = config.Context.Select(s => new { name = s.Name, header = s.Header, cacheSeconds = s.CacheSeconds }),
            }))
            .WithName("DevKitSlots");

        // v1-Kontrakt der SPA: der primäre Kontext-Slot unter seinem alten Namen.
        // Multi-Slot-Auswahl folgt mit der generischen Slot-UI (Ticket in docs/features.md).
        group.MapGet("/mandanten", async (
                bool? refresh,
                string? user,
                ContextSlotService slots,
                CancellationToken ct) =>
            {
                var list = await slots.GetAsync(user: user, forceRefresh: refresh ?? false, cancellationToken: ct);

                return Results.Ok(new
                {
                    source = slots.Source,
                    items = list.Select(x => new { id = x.Value, name = x.Label, beschreibung = x.Description }),
                });
            })
            .WithName("DevKitMandanten");

        group.MapGet("/slots/{name}", async (
                string name,
                bool? refresh,
                string? user,
                ContextSlotService slots,
                CancellationToken ct) =>
            {
                var list = await slots.GetAsync(name, user, refresh ?? false, ct);

                return Results.Ok(new { slot = name, source = slots.Source, items = list });
            })
            .WithName("DevKitSlotItems");

        return app;
    }
}
