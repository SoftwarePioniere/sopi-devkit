using DevKit.Core.Auth;
using DevKit.Core.Calls;
using DevKit.Core.Mailpit;
using DevKit.Core.OpenApi;

namespace DevKit.Host.Endpoints;

/// <summary>OpenAPI-Dokumente, der Operations-Index, direkte Calls und der Mailpit-Proxy.</summary>
public static class ApiEndpoints
{
    public static WebApplication MapApiEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api").WithTags("devkit");

        group.MapGet("/openapi/docs", async (DocStore store, CancellationToken ct) =>
            {
                var docs = await store.ListAsync(ct);

                return Results.Ok(new
                {
                    reachable = docs.Any(x => x.Reachable),
                    items     = docs
                });
            })
            .WithName("DevKitOpenApiDocs");

        group.MapGet("/openapi/docs/{doc}", async (string doc, bool? refresh, DocStore store, CancellationToken ct) =>
            {
                var raw = await store.GetRawAsync(doc, refresh ?? false, ct);

                return Results.Text(raw, "application/json");
            })
            .WithName("DevKitOpenApiDoc");

        group.MapPost("/openapi/refresh", async (
                string? doc,
                DocStore store,
                OperationIndex index,
                CancellationToken ct) =>
            {
                index.Invalidate(doc);

                if (string.IsNullOrWhiteSpace(doc))
                {
                    var count = await store.RefreshAsync(ct);
                    return Results.Ok(new { refreshed = count });
                }

                await store.GetRawAsync(doc, refresh: true, ct);
                var ops = await index.GetForDocAsync(doc, refresh: true, ct);

                return Results.Ok(new { refreshed = 1, operations = ops.Count });
            })
            .WithName("DevKitOpenApiRefresh");

        group.MapGet("/openapi/operations", async (
                string? doc,
                bool? refresh,
                OperationIndex index,
                CancellationToken ct) =>
            {
                var operations = await index.GetAsync(doc, refresh ?? false, ct);

                return Results.Ok(new
                {
                    count = operations.Count,
                    items = operations.Select(o => new
                    {
                        key            = o.Key,
                        doc            = o.Doc,
                        docShort       = DocName.ToShort(o.Doc),
                        operationId    = o.OperationId,
                        method         = o.Method,
                        path           = o.Path,
                        summary        = o.Summary,
                        tags           = o.Tags,
                        requiresAuth   = o.RequiresAuth,
                        hasBody        = o.HasBody,
                        parameters     = o.Parameters
                    })
                });
            })
            .WithName("DevKitOpenApiOperations");

        group.MapPost("/calls", (ApiCallRequest request, ApiCallService calls, CancellationToken ct) =>
                calls.ExecuteAsync(request, ct))
            .WithName("DevKitCall");

        group.MapGet("/calls", (string? doc, string? user, int? limit, string? source, CallHistory history) =>
                Results.Ok(history.List(doc, user, limit ?? 50, NormalizeSource(source))))
            .WithName("DevKitCalls");

        group.MapGet("/calls/{id}", (string id, CallHistory history) =>
                history.Find(id) is { } call
                    ? Results.Ok(call)
                    : Results.NotFound(new { status = 404, title = "Nicht gefunden", detail = $"Call '{id}' ist nicht in der History." }))
            .WithName("DevKitCallById");

        group.MapGet("/calls/{id}/http", async (string id, CallHistory history, DevTokenService tokens, CancellationToken ct) =>
            {
                var call = history.Find(id)
                           ?? throw new DevKit.Core.DevKitException($"Call '{id}' ist nicht in der History.", 404);

                var token = await tokens.GetTokenAsync(call.User, cancellationToken: ct);

                return Results.Text(HttpExport.Build(call, token.AccessToken), "text/plain");
            })
            .WithName("DevKitCallAsHttp");

        group.MapDelete("/calls", (CallHistory history) => Results.Ok(new { removed = history.Clear() }))
            .WithName("DevKitCallsClear");

        group.MapGet("/mailpit/messages", (string? to, int? limit, MailpitClient mailpit, CancellationToken ct) =>
                mailpit.ListAsync(to, limit ?? 25, ct))
            .WithName("DevKitMailpitMessages");

        group.MapGet("/mailpit/messages/{id}", (string id, MailpitClient mailpit, CancellationToken ct) =>
                mailpit.GetAsync(id, ct))
            .WithName("DevKitMailpitMessage");

        group.MapDelete("/mailpit/messages", async (MailpitClient mailpit, CancellationToken ct) =>
            {
                await mailpit.DeleteAllAsync(ct);
                return Results.Ok(new { cleared = true });
            })
            .WithName("DevKitMailpitClear");

        return app;
    }

    /// <summary>
    /// Quelle der History-Abfrage (ADR 0047): <c>all</c> (Standard), <c>manual</c> oder
    /// <c>system</c>. Unbekannte Werte sind ein 400.
    /// </summary>
    private static string NormalizeSource(string? source) => (source ?? "").Trim().ToLowerInvariant() switch
    {
        "" or "all" => "all",
        "manual"    => "manual",
        "system"    => "system",
        _           => throw new DevKit.Core.DevKitException(
            "source muss all, manual oder system sein.", 400)
    };
}
