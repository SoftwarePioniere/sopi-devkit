using System.Text;
using System.Text.Json.Nodes;
using DevKit.Core;
using DevKit.Core.Configuration;
using DevKit.Core.Scenarios;

namespace DevKit.Host.Endpoints;

/// <summary>
/// Start eines Laufs aus der SPA oder von curl. <c>MandantMode</c> und <c>NewMandantId</c> sind
/// optional; <c>Mandant</c> allein bedeutet weiterhin <c>existing</c> (ADR 0018).
/// </summary>
public sealed record StartRunRequest(
    string? Scenario,
    Dictionary<string, JsonNode?>? Params,
    string? Mandant,
    string? User,
    string? MandantMode = null,
    string? NewMandantId = null);

/// <summary>Szenario-Katalog, Läufe, Live-Stream und Artefakte (Plan 6.1/7.4).</summary>
public static class ScenarioEndpoints
{
    public static WebApplication MapScenarioEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api").WithTags("devkit");

        group.MapGet("/scenarios", (ScenarioCatalog catalog) =>
            {
                var items = catalog.LoadAll();

                return Results.Ok(new
                {
                    directory = catalog.Directory,
                    count     = items.Count,
                    items     = items.Select(x => x.Info)
                });
            })
            .WithName("DevKitScenarios");

        group.MapGet("/scenarios/{id}", (string id, ScenarioCatalog catalog, ScenarioDefaults defaults) =>
            {
                var hits = catalog.LoadAll();
                var hit  = hits.FirstOrDefault(x => string.Equals(x.Info.Id, id, StringComparison.OrdinalIgnoreCase));

                if (hit.Info is null)
                    throw new DevKitException($"Szenario '{id}' gibt es nicht.", 404);

                return Results.Ok(new
                {
                    scenario = hit.Info,
                    defaults = defaults.Get(hit.Info.Id),
                    yaml     = hit.Scenario?.Raw,
                    plan     = hit.Scenario is null ? null : Plan(catalog.BuildPlan(hit.Scenario))
                });
            })
            .WithName("DevKitScenario");

        group.MapPost("/runs", async (StartRunRequest request, ScenarioRunner runner, CancellationToken ct) =>
            {
                if (string.IsNullOrWhiteSpace(request.Scenario))
                    throw new DevKitException("scenario fehlt.", 400);

                var report = await runner.StartAsync(
                    request.Scenario,
                    new RunOptions(
                        request.User,
                        request.Mandant,
                        request.Params,
                        request.MandantMode,
                        request.NewMandantId),
                    ct);

                return Results.Ok(new
                {
                    id          = report.Id,
                    status      = report.Status,
                    mandant     = report.Mandant,
                    mandantMode = report.MandantMode
                });
            })
            .WithName("DevKitStartRun");

        group.MapGet("/runs", (int? limit, RunStore runs) =>
            {
                var all = runs.List(limit ?? 25);

                return Results.Ok(new
                {
                    count = all.Count,
                    items = all.Select(x => new
                    {
                        id          = x.Id,
                        scenarioId  = x.ScenarioId,
                        title       = x.Title,
                        status      = x.Status,
                        startedAt   = x.StartedAt,
                        finishedAt  = x.FinishedAt,
                        durationMs  = x.DurationMs,
                        mandant     = x.Mandant,
                        mandantMode = x.MandantMode,
                        user        = x.User,
                        stepCount   = x.StepCount,
                        failedCount = x.FailedCount
                    })
                });
            })
            .WithName("DevKitRuns");

        group.MapGet("/runs/{id}", (string id, RunStore runs) =>
            {
                var json = runs.GetJson(id);

                return json is null
                    ? Results.NotFound(new { status = 404, title = "Lauf nicht gefunden", detail = $"Lauf '{id}' gibt es nicht." })
                    : Results.Text(json, "application/json");
            })
            .WithName("DevKitRun");

        // SSE: ein Ereignis pro Zeilepaar, so wie es EventSource im Browser erwartet.
        group.MapGet("/runs/{id}/events", async (string id, HttpContext context, RunStore runs) =>
            {
                var (reader, unsubscribe) = runs.Subscribe(id);

                context.Response.Headers.ContentType     = "text/event-stream";
                context.Response.Headers.CacheControl    = "no-cache";
                context.Response.Headers["X-Accel-Buffering"] = "no";

                try
                {
                    await context.Response.WriteAsync("event: open\ndata: {}\n\n", context.RequestAborted);
                    await context.Response.Body.FlushAsync(context.RequestAborted);

                    await foreach (var runEvent in reader.ReadAllAsync(context.RequestAborted))
                    {
                        var payload = JsonSerializer.Serialize(runEvent, RunStore.JsonOptions);
                        await context.Response.WriteAsync($"event: {runEvent.Type}\ndata: {payload}\n\n", context.RequestAborted);
                        await context.Response.Body.FlushAsync(context.RequestAborted);
                    }

                    await context.Response.WriteAsync("event: close\ndata: {}\n\n", context.RequestAborted);
                    await context.Response.Body.FlushAsync(context.RequestAborted);
                }
                catch (OperationCanceledException)
                {
                    // Browser hat die Verbindung geschlossen.
                }
                finally
                {
                    unsubscribe();
                }
            })
            .WithName("DevKitRunEvents");

        group.MapGet("/runs/{id}/artifacts/{name}", (string id, string name, RunStore runs, DevKitConfig config) =>
            {
                var report = runs.Get(id)
                             ?? throw new DevKitException($"Lauf '{id}' gibt es nicht.", 404);

                return name.ToLowerInvariant() switch
                {
                    "report.json" => Results.Text(
                        runs.GetJson(id) ?? JsonSerializer.Serialize(report, RunStore.JsonOptions),
                        "application/json"),
                    "junit.xml" => Results.Text(Junit.Build(report), "application/xml"),
                    "run.http" => Results.Text(HttpArtifact.Build(report, config), "text/plain"),
                    _ => throw new DevKitException($"Artefakt '{name}' gibt es nicht (report.json, junit.xml, run.http).", 404)
                };
            })
            .WithName("DevKitRunArtifact");

        group.MapDelete("/runs", (RunStore runs) => Results.Ok(new { removed = runs.Clear() }))
            .WithName("DevKitRunsClear");

        return app;
    }

    private static object Plan(IReadOnlyList<PlanItem> items) => items.Select(PlanItem).ToList();

    private static object PlanItem(PlanItem item) => item.Macro is not null
        ? new { kind = "macro", name = item.Macro, steps = item.Children.Select(PlanItem).ToList() }
        : new
        {
            kind = item.Step!.Lookup is null ? "call" : "lookup",
            name = item.Step.Name ?? (item.Step.Lookup is { } lookup ? $"{lookup.Doc}.{lookup.Op}" : $"{item.Step.Doc}.{item.Step.Op}"),
            doc  = item.Step.Lookup?.Doc ?? item.Step.Doc,
            op   = item.Step.Lookup?.Op ?? item.Step.Op,
            user = item.Step.As,
            when = item.Step.When
        };
}

/// <summary>JUnit-XML aus einem Lauf — damit CI und IDE denselben Report lesen.</summary>
internal static class Junit
{
    public static string Build(RunReport report)
    {
        var builder = new StringBuilder();

        builder.AppendLine("""<?xml version="1.0" encoding="utf-8"?>""");
        builder.AppendLine(
            $"""<testsuites name="{Escape(report.ScenarioId)}" tests="{report.StepCount}" failures="{report.FailedCount}">""");
        builder.AppendLine(
            $"""  <testsuite name="{Escape(report.ScenarioId)}" tests="{report.StepCount}" failures="{report.FailedCount}" time="{report.DurationMs / 1000:0.###}">""");

        void Emit(StepReport step, string prefix)
        {
            var name = Escape(prefix + step.Name);

            if (step.Status == "failed")
            {
                builder.AppendLine($"""    <testcase name="{name}" time="{step.DurationMs / 1000:0.###}">""");
                builder.AppendLine($"""      <failure message="{Escape(step.Error ?? "fehlgeschlagen")}">{Escape(step.Error ?? "")}</failure>""");
                builder.AppendLine("    </testcase>");
            }
            else if (step.Kind != "macro")
            {
                var skipped = step.Status == "skipped" ? $"""<skipped message="{Escape(step.SkipReason ?? "übersprungen")}"/>""" : "";
                builder.AppendLine($"""    <testcase name="{name}" time="{step.DurationMs / 1000:0.###}">{skipped}</testcase>""");
            }

            foreach (var child in step.Children)
                Emit(child, prefix);
        }

        foreach (var step in report.Steps)
            Emit(step, "");

        builder.AppendLine("  </testsuite>");
        builder.AppendLine("</testsuites>");

        return builder.ToString();
    }

    private static string Escape(string text) => System.Security.SecurityElement.Escape(text) ?? "";
}

/// <summary>Der Lauf als `.http`-Datei: alle Calls in Reihenfolge, Token-Platzhalter statt Token.</summary>
internal static class HttpArtifact
{
    public static string Build(RunReport report, DevKitConfig config)
    {
        var slotHeader = config.Context.Count > 0 ? config.Context[0].Header : null;
        var builder = new StringBuilder();

        builder.AppendLine($"### Lauf {report.ScenarioId} ({report.Status}, {report.Mandant})");

        void Emit(StepReport step)
        {
            if (step.Method is not null && step.Url is not null)
            {
                builder.AppendLine();
                builder.AppendLine($"### {step.Name} — {step.User} @ {report.Mandant}");
                builder.AppendLine($"### {step.StatusCode} → {step.Status}");

                if (!string.IsNullOrWhiteSpace(step.RequestBody))
                {
                    builder.AppendLine($"### body: {Compact(step.RequestBody)}");
                }

                builder.AppendLine();
                builder.AppendLine($"{step.Method} {step.Url}");
                builder.AppendLine("Authorization: Bearer {{token}}");
                if (!string.IsNullOrWhiteSpace(slotHeader) && !string.IsNullOrWhiteSpace(report.Mandant))
                    builder.AppendLine($"{slotHeader}: {report.Mandant}");
                builder.AppendLine("X-Client-Version: {{clientVersion}}");

                if (!string.IsNullOrWhiteSpace(step.RequestBody))
                {
                    builder.AppendLine("Content-Type: application/json");
                    builder.AppendLine();
                    builder.AppendLine(step.RequestBody);
                }
            }

            foreach (var child in step.Children)
                Emit(child);
        }

        foreach (var step in report.Steps)
            Emit(step);

        return builder.ToString();
    }

    private static string Compact(string json) => json.ReplaceLineEndings(" ");
}
