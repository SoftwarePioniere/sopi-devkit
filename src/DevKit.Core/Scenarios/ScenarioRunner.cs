using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DevKit.Core.Auth;
using DevKit.Core.Calls;
using DevKit.Core.Configuration;
using DevKit.Core.Mailpit;
using DevKit.Core.Users;

namespace DevKit.Core.Scenarios;

/// <summary>
/// Was ein Lauf von außen mitbekommt: Benutzer, Mandant, Parameter und der explizite Mandantenmodus
/// (<c>new</c>/<c>existing</c>, ADR 0018).
/// </summary>
public sealed record RunOptions(
    string? User = null,
    string? Mandant = null,
    Dictionary<string, JsonNode?>? Params = null,
    string? MandantMode = null,
    string? NewMandantId = null);

/// <summary>
/// Führt einen Szenario-Plan über HTTP aus. Die Engine kennt nur <see cref="ApiCallService"/> und
/// die OpenAPI-Dokumente — keine API-Assemblies (ADR 0001). Läufe brechen beim ersten Fehler ab,
/// außer der Schritt erlaubt <c>continueOnError</c>.
/// </summary>
public sealed class ScenarioRunner(
    ScenarioCatalog catalog,
    ApiCallService calls,
    MailpitClient mailpit,
    DevUserCatalog users,
    DevTokenService tokens,
    RunStore runs,
    ScenarioDefaults defaults,
    IOptions<DevKitOptions> options,
    ILogger<ScenarioRunner> logger)
{
    private const int MaxResponseChars = 200_000;

    /// <summary>Startet den Lauf im Hintergrund und liefert den Report sofort (Status <c>running</c>).</summary>
    public async Task<RunReport> StartAsync(string scenarioId, RunOptions runOptions, CancellationToken cancellationToken = default)
    {
        var scenario = catalog.Get(scenarioId);

        // Validierung vor dem Start: kaputte doc/op-Referenzen sind ein Startfehler (ADR 0005).
        await catalog.ValidateAsync(scenario, cancellationToken);
        var plan = catalog.BuildPlan(scenario);

        var (report, scope) = Prepare(scenario, runOptions);
        ScenarioCatalog.ApplyBlockDefaults(plan, scope);

        _ = Task.Run(() => RunAsync(report, scenario, plan, scope, runOptions), CancellationToken.None);

        return report;
    }

    /// <summary>Führt den Lauf synchron aus (CLI, Tests) und liefert den fertigen Report.</summary>
    public async Task<RunReport> RunToEndAsync(string scenarioId, RunOptions runOptions, CancellationToken cancellationToken = default)
    {
        var scenario = catalog.Get(scenarioId);
        await catalog.ValidateAsync(scenario, cancellationToken);

        var plan = catalog.BuildPlan(scenario);
        var (report, scope) = Prepare(scenario, runOptions);
        ScenarioCatalog.ApplyBlockDefaults(plan, scope);

        await RunAsync(report, scenario, plan, scope, runOptions, cancellationToken);

        return report;
    }

    private (RunReport Report, VariableScope Scope) Prepare(Scenario scenario, RunOptions runOptions)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var id        = startedAt.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("n")[..6];

        var user = string.IsNullOrWhiteSpace(runOptions.User)
            ? scenario.DefaultUser ?? options.Value.DefaultUser
            : runOptions.User.Trim();

        var scope = new VariableScope(catalog.Directory, catalog.RepositoryRoot);

        scope.SetText("run.id", id);

        foreach (var (name, node) in scenario.Data)
            scope.SetData(name, node);
        scope.SetText("run.short", id[^6..]);

        foreach (var (name, defaultValue) in scenario.Params)
        {
            var provided = runOptions.Params?.FirstOrDefault(x => string.Equals(x.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
            var spec     = defaultValue as JsonObject;
            var value    = provided ?? spec?["default"] ?? defaultValue;
            scope.Set("params." + name, value);
        }

        if (runOptions.Params is not null)
            foreach (var (name, value) in runOptions.Params)
                scope.Set("params." + name, value);

        var (mode, mandant) = ResolveMandant(scenario, runOptions, scope, options.Value.NewContextTemplate);

        // Letzte Wahl pro Szenario merken (ADR 0018) — erst nach erfolgreicher Validierung, also
        // nie bei einem 400 aus ResolveMandant.
        defaults.Remember(scenario.Id, mode, mandant);

        scope.SetText("mandant", mandant);

        // Katalog-Benutzer als Variablen: {{users.TimoTechner.mail}}, {{users.TimoTechner.nachname}}, …
        var catalogUsers = new JsonArray();

        foreach (var devUser in users.All())
        {
            var node = new JsonObject
            {
                ["key"]         = devUser.Key,
                ["mail"]        = devUser.Mail,
                ["name"]        = devUser.Name,
                ["vorname"]     = devUser.Vorname,
                ["nachname"]    = devUser.Nachname,
                ["systemAdmin"] = devUser.SystemAdmin
            };

            catalogUsers.Add(node);
            scope.Set($"users.{devUser.Key}", node);

            // Flache Variablen, damit {{users.TimoTechner.mail}} ohne Pfad-Magie auflöst.
            foreach (var (field, value) in node)
                scope.Set($"users.{devUser.Key}.{field}", value);
        }

        scope.Set("users", catalogUsers);

        var report = new RunReport
        {
            Id          = id,
            ScenarioId  = scenario.Id,
            Title       = scenario.Title,
            StartedAt   = startedAt,
            Mandant     = mandant,
            MandantMode = mode,
            User        = user
        };

        runs.Add(report);
        runs.Publish(report, "run.started", null, new { scenario = scenario.Id, mandant, mode, user });

        return (report, scope);
    }

    /// <summary>Slug-Regel für neu angelegte Mandanten (ADR 0018); die API bleibt die letzte Instanz.</summary>
    private static readonly Regex MandantSlug = new("^[a-z0-9][a-z0-9-]{2,63}$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Löst Modus und Id eines Laufs auf (ADR 0018): <c>mandant</c> allein bleibt <c>existing</c>
    /// (Altverhalten), <c>new</c> kommt aus <c>newMandantId</c> oder der Szenario-Vorlage.
    /// </summary>
    private static (string Mode, string Mandant) ResolveMandant(
        Scenario scenario,
        RunOptions runOptions,
        VariableScope scope,
        string newContextTemplate)
    {
        var requestedMode = string.IsNullOrWhiteSpace(runOptions.MandantMode)
            ? null
            : runOptions.MandantMode.Trim().ToLowerInvariant();
        var mandant      = string.IsNullOrWhiteSpace(runOptions.Mandant) ? null : runOptions.Mandant.Trim();
        var newMandantId = string.IsNullOrWhiteSpace(runOptions.NewMandantId) ? null : runOptions.NewMandantId.Trim();

        if (requestedMode is not (null or "new" or "existing"))
            throw new DevKitException(
                $"mandantMode '{runOptions.MandantMode}' ist unbekannt — erlaubt sind 'new' und 'existing'.", 400);

        var mode = requestedMode ?? (mandant is null ? scenario.Mandant.Mode : "existing");

        if (mode == "new" && mandant is not null)
            throw new DevKitException(
                $"mandantMode 'new' legt einen neuen Mandanten an; 'mandant: {mandant}' passt nicht dazu. "
                + "Nutze mandantMode 'existing' oder lasse mandant weg.", 400);

        if (mode == "existing" && newMandantId is not null)
            throw new DevKitException(
                $"newMandantId '{newMandantId}' gilt nur für mandantMode 'new'.", 400);

        if (mode == "existing")
        {
            return ("existing", mandant ?? scenario.Mandant.Id
                ?? throw new DevKitException(
                    $"Szenario '{scenario.Id}' läuft mit mode: existing, nennt aber keine Mandant-Id.", 400));
        }

        // new: newMandantId ist literal (nicht gerendert), sonst die Vorlage des Szenarios.
        var created = newMandantId ?? scope.RenderText(scenario.Mandant.Id ?? newContextTemplate);

        if (!MandantSlug.IsMatch(created))
            throw new DevKitException(
                $"Mandant-Id '{created}' ist kein gültiger Slug — erwartet '^[a-z0-9][a-z0-9-]{{2,63}}$' "
                + "(3–64 Zeichen aus a–z, 0–9 und '-', beginnend mit Buchstabe oder Ziffer).", 400);

        return ("new", created);
    }

    private async Task RunAsync(
        RunReport report,
        Scenario scenario,
        IReadOnlyList<PlanItem> plan,
        VariableScope scope,
        RunOptions runOptions,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var counter   = new Counter();

        try
        {
            var user = report.User;

            foreach (var item in plan)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    report.Status = "cancelled";
                    return;
                }

                var ok = await RunItemAsync(report, item, report.Steps, user, scope, counter, cancellationToken);

                if (!ok)
                    break;
            }

            // Ein Schritt mit continueOnError läuft weiter, der Lauf gilt aber trotzdem als rot.
            report.Status = report.FailedCount > 0 ? "failed" : "ok";
        }
        catch (OperationCanceledException)
        {
            report.Status = "cancelled";
        }
        catch (Exception ex)
        {
            report.Status = "failed";
            report.Error  = ex.Message;

            logger.LogWarning(ex, "Szenario {Scenario} abgebrochen", scenario.Id);
        }
        finally
        {
            stopwatch.Stop();
            report.DurationMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1);

            foreach (var (name, value) in scope.Values)
                report.Variables[name] = value;

            runs.Complete(report);

            logger.LogInformation(
                "Szenario {Scenario} → {Status} in {Duration}ms ({Steps} Schritte, Mandant {Mandant})",
                scenario.Id,
                report.Status,
                report.DurationMs,
                report.Steps.Count,
                report.Mandant);
        }
    }

    /// <summary>Führt einen Plan-Knoten aus; <c>false</c> heißt „Lauf abbrechen".</summary>
    private async Task<bool> RunItemAsync(
        RunReport report,
        PlanItem item,
        List<StepReport> target,
        string user,
        VariableScope scope,
        Counter counter,
        CancellationToken cancellationToken)
    {
        if (item.Macro is not null)
            return await RunMacroAsync(report, item, target, user, scope, counter, cancellationToken);

        using var frame = scope.Push(item.Vars);

        var step = item.Step!;
        var name = step.Name ?? step switch
        {
            { Lookup: { } lookup } => $"lookup {lookup.Doc}.{lookup.Op}",
            { Mail: { } mail } => $"mail → {mail.To ?? "*"}",
            _ => $"{step.Doc}.{step.Op}"
        };

        var stepReport = new StepReport
        {
            Index = ++counter.Value,
            Name  = name,
            Kind  = step.Lookup is not null ? "lookup" : step.Mail is not null ? "mail" : "call",
            Doc   = step.Lookup?.Doc ?? step.Doc,
            Op    = step.Lookup?.Op ?? step.Op,
            User  = step.As ?? user
        };

        target.Add(stepReport);
        runs.Publish(report, "step.started", name, new { index = stepReport.Index, kind = stepReport.Kind });

        var skip = SkipReason(report, step, scope);

        if (skip is not null)
        {
            stepReport.Status     = "skipped";
            stepReport.SkipReason = skip;
            runs.Publish(report, "step.finished", name, new { status = "skipped", reason = skip });
            return true;
        }

        var stopwatch = Stopwatch.StartNew();
        var ok        = true;

        try
        {
            var skipIf = item.SkipIf ?? step.SkipIf;

            if (skipIf is not null && await AlreadyPresentAsync(report, skipIf, step.As ?? user, scope, cancellationToken))
            {
                stepReport.Status     = "skipped";
                stepReport.SkipReason = "Zustand existiert bereits (skipIf)";
                runs.Publish(report, "step.finished", name, new { status = "skipped", reason = stepReport.SkipReason });
                return true;
            }

            ok = step switch
            {
                { Lookup: not null } => await RunLookupAsync(report, step, stepReport, step.As ?? user, scope, cancellationToken),
                { Mail: not null } => await RunMailAsync(step, stepReport, scope, cancellationToken),
                _ => await RunCallAsync(report, step, stepReport, step.As ?? user, scope, cancellationToken)
            };

            if (ok)
                stepReport.Status = "ok";
            else
                stepReport.Status = "failed";
        }
        catch (DevKitException ex)
        {
            ok                = false;
            stepReport.Status = "failed";
            stepReport.Error  = ex.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ok                = false;
            stepReport.Status = "failed";
            stepReport.Error  = ex.Message;
        }
        finally
        {
            stopwatch.Stop();
            stepReport.DurationMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1);

            runs.Publish(report, "step.finished", name, new
            {
                status     = stepReport.Status,
                durationMs = stepReport.DurationMs,
                error      = stepReport.Error,
                saved      = stepReport.Saved
            });
        }

        return ok || step.ContinueOnError;
    }

    private async Task<bool> RunMacroAsync(
        RunReport report,
        PlanItem item,
        List<StepReport> target,
        string user,
        VariableScope scope,
        Counter counter,
        CancellationToken cancellationToken)
    {
        using var frame = scope.Push(item.Vars);

        var kind = item.Signal is null ? "macro" : "signal";

        var macroReport = new StepReport
        {
            Index = ++counter.Value,
            Name  = item.Macro!,
            Kind  = kind
        };

        target.Add(macroReport);
        runs.Publish(report, "step.started", item.Macro, new { index = macroReport.Index, kind });

        if (item.SkipIf is not null && await AlreadyPresentAsync(report, item.SkipIf, user, scope, cancellationToken))
        {
            macroReport.Status     = "skipped";
            macroReport.SkipReason = "Zustand existiert bereits (skipIf)";
            runs.Publish(report, "step.finished", item.Macro, new { status = "skipped", reason = macroReport.SkipReason });
            return true;
        }

        var stopwatch = Stopwatch.StartNew();
        var ok        = item.Signal is null
            ? await RunChildrenAsync(report, item, macroReport, user, scope, counter, cancellationToken)
            : await RunSignalAsync(report, item, macroReport, user, scope, counter, cancellationToken);

        stopwatch.Stop();
        macroReport.DurationMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1);
        macroReport.Status     = ok ? "ok" : "failed";

        runs.Publish(report, "step.finished", item.Macro, new
        {
            status     = macroReport.Status,
            durationMs = macroReport.DurationMs,
            kind,
            error      = macroReport.Error,
            signals    = macroReport.Signals.Count
        });

        return ok;
    }

    private async Task<bool> RunChildrenAsync(
        RunReport report,
        PlanItem item,
        StepReport macroReport,
        string user,
        VariableScope scope,
        Counter counter,
        CancellationToken cancellationToken)
    {
        foreach (var child in item.Children)
        {
            var ok = await RunItemAsync(report, child, macroReport.Children, user, scope, counter, cancellationToken);

            if (!ok)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Öffnet vor den Kindern eine SignalR-Verbindung, sammelt live, prüft nach dem Block
    /// <c>expect</c>/<c>absent</c> und schließt die Verbindung in jedem Fall (ADR 0029).
    /// </summary>
    private async Task<bool> RunSignalAsync(
        RunReport report,
        PlanItem item,
        StepReport macroReport,
        string user,
        VariableScope scope,
        Counter counter,
        CancellationToken cancellationToken)
    {
        var signal = item.Signal!;
        var wait   = signal.Wait ?? new WaitSpec();
        var rooms  = signal.Rooms.Select(scope.RenderText).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        var events = signal.On.Select(scope.RenderText).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        var expect = RenderSignalExpect(signal.Expect, scope);
        var absent = RenderSignalExpect(signal.Absent, scope);
        var url    = options.Value.ApiUrl.TrimEnd('/') + options.Value.WebSocketRoute;

        SignalCollector? collector;

        try
        {
            var token = await tokens.GetTokenAsync(user, cancellationToken: cancellationToken);
            collector = await SignalCollector.ConnectAsync(
                url, token.AccessToken, rooms, events, report.Mandant, cancellationToken);
        }
        catch (DevKitException ex)
        {
            macroReport.Error = ex.Message;
            return false;
        }

        try
        {
            var childrenOk = await RunChildrenAsync(report, item, macroReport, user, scope, counter, cancellationToken);

            if (!childrenOk)
                return false;

            var deadline = DateTimeOffset.UtcNow.Add(wait.Timeout);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                macroReport.Signals = collector.Received.ToList();

                if (EvaluateSignals(collector.Received, expect, absent, out var error))
                    return true;

                if (DateTimeOffset.UtcNow >= deadline)
                {
                    macroReport.Error = error;
                    return false;
                }

                await Task.Delay(wait.Interval, cancellationToken);
            }
        }
        finally
        {
            await collector.DisposeAsync();
        }
    }

    private static SignalExpect? RenderSignalExpect(SignalExpect? expect, VariableScope scope)
    {
        if (expect is null)
            return null;

        return new SignalExpect
        {
            Room   = expect.Room is null ? null : scope.RenderText(expect.Room),
            On     = expect.On is null ? null : scope.RenderText(expect.On),
            Type   = expect.Type is null ? null : scope.RenderText(expect.Type),
            Count  = expect.Count,
            Assert = scope.Render(expect.Assert) as JsonObject
        };
    }

    private static bool EvaluateSignals(
        IReadOnlyList<SignalReport> received,
        SignalExpect? expect,
        SignalExpect? absent,
        out string? error)
    {
        error = null;

        if (absent is not null)
        {
            var hits = FilterSignals(received, absent);

            if (hits.Count > 0)
            {
                error = $"Signal war nicht erwartet (absent), empfangen: {DescribeSignals(hits)}.";
                return false;
            }
        }

        if (expect is not null)
        {
            var hits = FilterSignals(received, expect);

            if (hits.Count < Math.Max(1, expect.Count))
            {
                error = $"Erwartet mindestens {Math.Max(1, expect.Count)} Signal(e) {DescribeFilter(expect)}"
                        + $" — empfangen: {hits.Count} passend, {received.Count} insgesamt"
                        + (received.Count == 0 ? "." : $": {DescribeSignals(received)}.")
                        + " Live sieht nur abonnierte Rooms/Events; „alle Rooms“ bleibt dem Collector vorbehalten.";
                return false;
            }

            if (expect.Assert is not null)
            {
                foreach (var (path, expected) in expect.Assert)
                {
                    var actual = JsonPathLite.First(hits[0].Payload, path);

                    if (!JsonValues.Equal(actual, expected))
                    {
                        error = $"Signal-Assert '{path}': war '{JsonValues.AsText(actual)}', erwartet "
                                + $"'{JsonValues.AsText(expected)}'.";
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private static List<SignalReport> FilterSignals(IReadOnlyList<SignalReport> received, SignalExpect expect) =>
        received.Where(signal =>
            (expect.Room is null || string.Equals(signal.Room, expect.Room, StringComparison.OrdinalIgnoreCase))
            && (expect.On is null || string.Equals(signal.On, expect.On, StringComparison.OrdinalIgnoreCase))
            && (expect.Type is null || string.Equals(signal.Method, expect.Type, StringComparison.OrdinalIgnoreCase)))
            .ToList();

    private static string DescribeFilter(SignalExpect expect)
    {
        var parts = new List<string>();

        if (expect.Room is not null)
            parts.Add($"room '{expect.Room}'");

        if (expect.On is not null)
            parts.Add($"on '{expect.On}'");

        if (expect.Type is not null)
            parts.Add($"type '{expect.Type}'");

        return parts.Count == 0 ? "(ohne Filter)" : $"({string.Join(", ", parts)})";
    }

    private static string DescribeSignals(IReadOnlyList<SignalReport> signals) =>
        string.Join("; ", signals.Select(signal =>
            $"room={signal.Room ?? "—"}, on={signal.On ?? "—"}, method={signal.Method ?? "—"}"));

    private async Task<bool> RunCallAsync(
        RunReport report,
        ScenarioStep step,
        StepReport stepReport,
        string user,
        VariableScope scope,
        CancellationToken cancellationToken)
    {
        var query   = scope.RenderMap(step.Query);
        var headers = scope.RenderMap(step.Headers);
        var body    = scope.Render(step.Body);

        var result = await calls.ExecuteAsync(new ApiCallRequest
        {
            Doc         = step.Doc,
            OperationId = step.Op,
            PathParams  = scope.RenderMap(step.PathParams),
            Query       = query,
            Headers     = headers,
            Body        = body,
            RawBody     = step.RawBody is null ? null : scope.RenderText(step.RawBody),
            ContentType = step.ContentType,
            User        = user,
            Mandant     = report.Mandant
        }, cancellationToken);

        Fill(stepReport, result);

        var expected = step.Expect?.Status is { Count: > 0 } expectedStatus ? expectedStatus : null;

        var statusOk = expected is not null
            ? expected.Contains(result.Status)
            : result.Status is >= 200 and < 300;

        if (!statusOk)
        {
            stepReport.Error = result.Error
                               ?? $"Status {result.Status}, erwartet {string.Join("/", expected ?? [])}"
                               + (string.IsNullOrWhiteSpace(result.ResponseBody) ? "" : $": {Trim(result.ResponseBody)}");

            return false;
        }

        if (step.Expect?.Headers is { } headerExpectations)
        {
            foreach (var (name, value) in scope.RenderMap(headerExpectations)!)
            {
                if (!result.RequestHeaders.TryGetValue(name, out var sent))
                {
                    stepReport.Error = $"Header '{name}' wurde nicht gesendet.";
                    return false;
                }

                if (!string.Equals(sent, value, StringComparison.Ordinal))
                {
                    stepReport.Error = $"Header '{name}' war '{sent}', erwartet '{value}'.";
                    return false;
                }
            }
        }

        SaveValues(step, stepReport, scope, result.ResponseBody);

        foreach (var verify in step.Verify)
        {
            var verifyReport = await RunVerifyAsync(report, verify, user, scope, cancellationToken);
            stepReport.Verifies.Add(verifyReport);

            if (verifyReport.Status != "ok")
            {
                stepReport.Error = verifyReport.Error ?? $"Verify {verify.Doc}.{verify.Op} fehlgeschlagen.";
                return false;
            }
        }

        return true;
    }

    private async Task<bool> RunLookupAsync(
        RunReport report,
        ScenarioStep step,
        StepReport stepReport,
        string user,
        VariableScope scope,
        CancellationToken cancellationToken)
    {
        var lookup = step.Lookup!;

        var result = await calls.ExecuteAsync(new ApiCallRequest
        {
            Doc         = lookup.Doc,
            OperationId = lookup.Op,
            PathParams  = scope.RenderMap(lookup.PathParams),
            Query       = scope.RenderMap(lookup.Query),
            User        = user,
            Mandant     = report.Mandant
        }, cancellationToken);

        Fill(stepReport, result);

        if (!result.IsSuccess)
        {
            stepReport.Error = result.Error ?? $"Status {result.Status}: {Trim(result.ResponseBody)}";
            return false;
        }

        var body     = Parse(result.ResponseBody);
        var filtered = JsonPathLite.Filter(body, RenderWhere(lookup.Where, scope));

        var found = filtered switch
        {
            JsonArray array => array.Count > 0,
            null => false,
            _ => true
        };

        stepReport.ResponseBody = filtered?.ToJsonString(RunStore.JsonOptions) ?? "null";

        if (!found && lookup.Required)
        {
            stepReport.Error = "Lookup lieferte keinen Treffer (required: true).";
            return false;
        }

        SaveValues(lookup.Save, stepReport, scope, filtered);

        return true;
    }

    /// <summary>Prüft die Mailbox über Mailpit (Einladungen, Benachrichtigungen).</summary>
    private async Task<bool> RunMailAsync(
        ScenarioStep step,
        StepReport stepReport,
        VariableScope scope,
        CancellationToken cancellationToken)
    {
        var mail      = step.Mail!;
        var wait      = mail.Wait ?? new WaitSpec();
        var to        = string.IsNullOrWhiteSpace(mail.To) ? null : scope.RenderText(mail.To!);
        var subject   = string.IsNullOrWhiteSpace(mail.Subject) ? null : scope.RenderText(mail.Subject!);
        var stopwatch = Stopwatch.StartNew();
        var deadline  = DateTimeOffset.UtcNow.Add(wait.Timeout);
        var attempts  = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempts++;

            var payload  = await mailpit.ListAsync(to, 100, cancellationToken);
            var messages = (payload["messages"] as JsonArray ?? [])
                .OfType<JsonObject>()
                .Where(m => subject is null
                            || (m["Subject"]?.ToString() ?? "").Contains(subject, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var ok = mail.Absent ? messages.Count == 0 : messages.Count >= Math.Max(1, mail.Count);

            stepReport.ResponseBody = new JsonArray(messages.Select(m => (JsonNode?)m.DeepClone()).ToArray())
                .ToJsonString(RunStore.JsonOptions);

            if (ok)
            {
                stepReport.Status = "ok";

                if (!mail.Absent && mail.Save is not null)
                {
                    var first = messages[0];

                    foreach (var (name, path) in mail.Save)
                    {
                        var value = JsonPathLite.First(first, scope.RenderText(path));

                        if (value is not null)
                        {
                            scope.Set(name, value);
                            stepReport.Saved[name] = JsonValues.AsText(value);
                        }
                    }
                }

                break;
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                stepReport.Error = mail.Absent
                    ? $"{messages.Count} Mail(s) gefunden, erwartet keine (nach {wait.Timeout.TotalSeconds:0.#}s)"
                    : $"Erwartet mindestens {Math.Max(1, mail.Count)} Mail(s)"
                      + (to is null ? "" : $" an {to}")
                      + (subject is null ? "" : $" mit Betreff '{subject}'")
                      + $" — gefunden: {messages.Count} (nach {wait.Timeout.TotalSeconds:0.#}s, {attempts} Versuche)";

                stepReport.Status = "failed";
                break;
            }

            await Task.Delay(wait.Interval, cancellationToken);
        }

        stopwatch.Stop();
        stepReport.DurationMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1);

        return stepReport.Status == "ok";
    }

    private async Task<VerifyReport> RunVerifyAsync(
        RunReport report,
        VerifySpec verify,
        string user,
        VariableScope scope,
        CancellationToken cancellationToken)
    {
        var verifyReport = new VerifyReport
        {
            Doc = verify.Doc ?? verify.Op!,
            Op  = verify.Op!
        };

        var wait = verify.Wait ?? new WaitSpec();
        var stopwatch = Stopwatch.StartNew();
        var deadline  = DateTimeOffset.UtcNow.Add(wait.Timeout);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            verifyReport.Attempts++;
            verifyReport.Asserts.Clear();

            var result = await calls.ExecuteAsync(new ApiCallRequest
            {
                Doc         = verify.Doc,
                OperationId = verify.Op,
                PathParams  = scope.RenderMap(verify.Args),
                Query       = scope.RenderMap(verify.Query),
                User        = user,
                Mandant     = report.Mandant
            }, cancellationToken);

            verifyReport.StatusCode = result.Status;

            var body       = Parse(result.ResponseBody);
            var where      = RenderWhere(verify.Where, scope);
            var assertSpec = RenderWhere(verify.Assert, scope);
            var filtered   = JsonPathLite.Filter(body, where);

            if (verify.Absent)
            {
                // Abwesenheit: 404 oder ein leerer Treffer.
                var absent = result.Status == 404 || filtered is null or JsonArray { Count: 0 };

                if (!absent && result.IsSuccess)
                {
                    verifyReport.Error = "Erwartet: kein Treffer — die Suche lieferte aber Daten.";
                }
                else
                {
                    verifyReport.Status = "ok";

                    if (result.IsSuccess)
                        verifyReport.Asserts.AddRange(Asserts.Evaluate(filtered, assertSpec));
                }
            }
            else if (!result.IsSuccess)
            {
                verifyReport.Error = result.Error ?? $"Status {result.Status}: {Trim(result.ResponseBody)}";
            }
            else
            {
                var outcomes = Asserts.Evaluate(filtered, assertSpec);
                verifyReport.Asserts.AddRange(outcomes);

                var failed = outcomes.Where(x => !x.Passed).ToList();

                verifyReport.Error = failed.Count == 0
                    ? null
                    : string.Join("; ", failed.Select(x => x.Message));

                if (failed.Count == 0)
                    verifyReport.Status = "ok";
            }

            if (verifyReport.Status == "ok")
                break;

            if (DateTimeOffset.UtcNow >= deadline)
            {
                verifyReport.Status = "failed";
                verifyReport.Error  = (verifyReport.Error ?? "Verify fehlgeschlagen")
                                      + $" (nach {wait.Timeout.TotalSeconds:0.#}s, {verifyReport.Attempts} Versuche)";
                break;
            }

            await Task.Delay(wait.Interval, cancellationToken);
        }

        stopwatch.Stop();
        verifyReport.DurationMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1);

        return verifyReport;
    }

    private async Task<bool> AlreadyPresentAsync(
        RunReport report,
        SkipIfSpec skipIf,
        string user,
        VariableScope scope,
        CancellationToken cancellationToken)
    {
        var result = await calls.ExecuteAsync(new ApiCallRequest
        {
            Doc         = skipIf.Doc,
            OperationId = skipIf.Op,
            PathParams  = scope.RenderMap(skipIf.PathParams),
            Query       = scope.RenderMap(skipIf.Query),
            User        = user,
            Mandant     = report.Mandant
        }, cancellationToken);

        if (!result.IsSuccess)
            return false;

        var filtered = JsonPathLite.Filter(Parse(result.ResponseBody), RenderWhere(skipIf.Where, scope));

        return filtered switch
        {
            JsonArray array => array.Count > 0,
            null => false,
            _ => true
        };
    }

    private static string? SkipReason(RunReport report, ScenarioStep step, VariableScope scope)
    {
        if (string.IsNullOrWhiteSpace(step.When))
            return null;

        var when = step.When.Trim();

        var matches = when switch
        {
            "mode.new" => report.MandantMode == "new",
            "mode.existing" => report.MandantMode == "existing",
            _ => JsonValues.IsTruthy(JsonValue.Create(scope.RenderText(when)))
        };

        return matches ? null : $"when: {when}";
    }

    private static JsonObject? RenderWhere(JsonObject? where, VariableScope scope) => scope.Render(where) as JsonObject;

    private static void SaveValues(ScenarioStep step, StepReport stepReport, VariableScope scope, string? responseBody) =>
        SaveValues(step.Save, stepReport, scope, Parse(responseBody));

    private static void SaveValues(
        Dictionary<string, string>? save,
        StepReport stepReport,
        VariableScope scope,
        JsonNode? body)
    {
        if (save is null)
            return;

        foreach (var (name, path) in save)
        {
            var renderedPath = scope.RenderText(path);
            var value        = JsonPathLite.First(body, renderedPath);

            if (value is null)
                throw new DevKitException($"save '{name}': JSONPath '{renderedPath}' trifft nichts.");

            if (scope.TryGet(name, out _))
                throw new DevKitException($"save '{name}': Variable gibt es schon.");

            scope.Set(name, value);
            stepReport.Saved[name] = JsonValues.AsText(value) ?? value.ToJsonString();
        }
    }

    private static void Fill(StepReport stepReport, ApiCallResult result)
    {
        stepReport.Method       = result.Method;
        stepReport.Url          = result.Url;
        stepReport.StatusCode   = result.Status;
        stepReport.DurationMs   = result.DurationMs;
        stepReport.RequestBody  = result.RequestBody;
        stepReport.ResponseBody = result.ResponseBody is { Length: > MaxResponseChars }
            ? result.ResponseBody[..MaxResponseChars]
            : result.ResponseBody;

        if (result.Error is not null)
            stepReport.Error = result.Error;
    }

    private static JsonNode? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return JsonValue.Create(json);
        }
    }

    private static string Trim(string? text) =>
        text is null ? "" : text.Length > 300 ? text[..300] + "…" : text;

    /// <summary>Laufender Schritt-Index über verschachtelte Makros hinweg (async kennt kein ref).</summary>
    private sealed class Counter
    {
        public int Value;
    }
}
