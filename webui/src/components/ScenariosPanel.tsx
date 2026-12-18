import { useEffect, useMemo, useRef, useState } from "react";
import type { RunDetail, ScenarioDetail, ScenarioInfo, StepReport, VerifyReport } from "../lib/api";
import { api } from "../lib/api";
import { formatDateTime, formatMs } from "../lib/format";
import { queryKeys, useMandanten, useNow, useRefreshMandanten, useRuns } from "../lib/hooks";
import { relativeTimeAt } from "../lib/workbench";
import { useQueryClient } from "@tanstack/react-query";
import { CopyButton, Empty, ErrorBox, Spinner, StatusPill } from "./atoms";

type MandantMode = "new" | "existing";

const runTone: Record<string, string> = {
  ok: "text-ok border-ok/40 bg-ok/10",
  failed: "text-err border-err/40 bg-err/10",
  running: "text-accent border-accent/40 bg-accent/10",
  cancelled: "text-warn border-warn/40 bg-warn/10",
  skipped: "text-muted border-line2 bg-panel2",
};

function RunBadge({ status }: { status: string }) {
  return (
    <span className={`rounded border px-1.5 py-[1px] font-mono text-[10.5px] font-semibold ${runTone[status] ?? runTone.skipped}`}>
      {status}
    </span>
  );
}

function defaultParams(scenario: ScenarioInfo | null): Record<string, string> {
  const result: Record<string, string> = {};
  if (!scenario) return result;

  for (const [name, spec] of Object.entries(scenario.params ?? {})) {
    const value = typeof spec === "object" && spec !== null ? (spec as { default?: unknown }).default : spec;
    result[name] = value === undefined || value === null ? "" : String(value);
  }

  return result;
}

/**
 * Szenarien: links der Katalog und die letzten Läufe, rechts Parameter, Lauf und Timeline.
 * Während ein Lauf läuft, hängt die Ansicht am SSE-Strom des Hosts; danach kommt der
 * vollständige Report (inkl. Asserts) aus `/api/runs/{id}`.
 */
export function ScenariosPanel() {
  const [scenarios, setScenarios] = useState<ScenarioInfo[]>([]);
  const [directory, setDirectory] = useState("");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [detail, setDetail] = useState<ScenarioDetail | null>(null);
  const [params, setParams] = useState<Record<string, string>>({});
  const [mandantMode, setMandantMode] = useState<MandantMode>("existing");
  const [mandant, setMandant] = useState("");
  const [newMandantId, setNewMandantId] = useState("");
  const [mandantFilter, setMandantFilter] = useState("");
  const [runId, setRunId] = useState<string | null>(null);
  const [run, setRun] = useState<RunDetail | null>(null);
  const [live, setLive] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const streamRef = useRef<EventSource | null>(null);

  const mandanten = useMandanten();
  const refreshMandanten = useRefreshMandanten();
  // Poll alle 5 s statt „nur beim eigenen run.finished" (ADR 0037): fremde Läufe und Statuswechsel
  // kommen so auch ohne offene SSE-Verbindung an.
  const runs = useRuns(25);
  const runItems = runs.data?.items ?? [];
  const now = useNow(10_000);
  const queryClient = useQueryClient();

  const selected = useMemo(() => scenarios.find((item) => item.id === selectedId) ?? null, [scenarios, selectedId]);

  const mandantItems = mandanten.data?.items ?? [];
  const filteredMandanten = useMemo(() => {
    const needle = mandantFilter.trim().toLowerCase();
    if (!needle) return mandantItems;

    return mandantItems.filter(
      (item) =>
        item.id.toLowerCase().includes(needle) || (item.name ?? "").toLowerCase().includes(needle)
    );
  }, [mandantItems, mandantFilter]);

  // `mode: new`-Szenarien laufen gegen einen bestehenden Mandanten nur idempotent (ADR 0004).
  const existingOnNewScenario = selected?.mandantMode === "new" && mandantMode === "existing";
  const planLacksMandantBlock =
    mandantMode === "new" &&
    Boolean(detail?.plan) &&
    !(detail?.plan ?? []).some((item) => item.kind === "macro" && item.name === "mandant.anlegen");
  const slugAlreadyExists =
    mandantMode === "new" &&
    newMandantId.trim() !== "" &&
    mandantItems.some((item) => item.id === newMandantId.trim());

  async function loadCatalog() {
    try {
      const catalog = await api.scenarios();
      setScenarios(catalog.items);
      setDirectory(catalog.directory);

      if (!selectedId && catalog.items.length > 0) setSelectedId(catalog.items[0].id);
    } catch (cause) {
      setError((cause as Error).message);
    }
  }

  useEffect(() => {
    void loadCatalog();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    if (!selectedId) return;

    let cancelled = false;
    setDetail(null);

    api
      .scenario(selectedId)
      .then((value) => {
        if (cancelled) return;
        setDetail(value);
        setParams(defaultParams(value.scenario));

        // Letzte Wahl des Szenarios (ADR 0018) hat Vorrang vor der Szenario-Vorlage.
        const defaults = value.defaults ?? null;
        const nextMode: MandantMode = (defaults?.mode ?? value.scenario.mandantMode) === "new" ? "new" : "existing";
        setMandantMode(nextMode);
        setMandant(nextMode === "existing" ? (defaults?.mandant ?? value.scenario.mandantId ?? "") : "");
        setNewMandantId(nextMode === "new" ? (defaults?.newMandantId ?? "") : "");
        setMandantFilter("");
        setRun(null);
        setRunId(null);
        setLive([]);
      })
      .catch((cause: Error) => !cancelled && setError(cause.message));

    return () => {
      cancelled = true;
    };
  }, [selectedId]);

  // SSE: während des Laufs nur Fortschritt, am Ende den vollständigen Report laden.
  useEffect(() => {
    if (!runId) return;

    const currentRunId = runId;

    streamRef.current?.close();
    const source = new EventSource(`/api/runs/${encodeURIComponent(currentRunId)}/events`);
    streamRef.current = source;

    let finished = false;

    function onEvent(event: MessageEvent, type: string) {
      try {
        const payload = JSON.parse(event.data) as { step?: string; data?: { status?: string; kind?: string } };
        const label = payload.step ? `${type.replace("step.", "")} · ${payload.step}` : type;

        if (type === "step.started" || type === "step.finished") {
          setLive((prev) => [...prev.slice(-200), `${new Date().toLocaleTimeString("de-DE", { hour12: false })} ${label}${payload.data?.status ? ` → ${payload.data.status}` : ""}`]);
        }

        if (type === "run.finished") {
          finished = true;
          void api.run(currentRunId).then(setRun).catch(() => undefined);
          void queryClient.invalidateQueries({ queryKey: queryKeys.runs(25) });
          // Ein Lauf kann einen Mandanten anlegen: Liste am 60-s-Host-Cache vorbei neu laden.
          refreshMandanten.mutate();
          source.close();
        }
      } catch {
        // Ereignis ohne JSON (open/close) ignorieren.
      }
    }

    for (const type of ["step.started", "step.finished", "run.started", "run.finished"]) {
      source.addEventListener(type, (event) => onEvent(event as MessageEvent, type));
    }

    source.onerror = () => {
      source.close();
      if (!finished) void api.run(currentRunId).then(setRun).catch(() => undefined);
    };

    return () => source.close();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [runId]);

  async function start() {
    if (!selected) return;

    setBusy(true);
    setError(null);
    setRun(null);
    setLive([]);

    try {
      const body: Record<string, unknown> = {};

      for (const [name, value] of Object.entries(params)) {
        if (value.trim() === "") continue;
        body[name] = value;
      }

      const started = await api.startRun({
        scenario: selected.id,
        params: Object.keys(body).length > 0 ? body : undefined,
        // Explizites Modell (ADR 0018): je Modus genau das passende Feld, nie beide.
        mandantMode,
        ...(mandantMode === "new"
          ? { newMandantId: newMandantId.trim() === "" ? undefined : newMandantId.trim() }
          : { mandant: mandant.trim() === "" ? undefined : mandant.trim() }),
      });

      setRunId(started.id);
      await runs.refetch();
    } catch (cause) {
      setError((cause as Error).message);
    } finally {
      setBusy(false);
    }
  }

  const steps = run?.steps ?? [];

  return (
    <div className="flex h-full min-h-0 flex-col lg:flex-row">
      <aside className="flex max-h-[45vh] w-full shrink-0 flex-col border-b border-line bg-panel lg:max-h-none lg:w-[340px] lg:border-r lg:border-b-0">
        <div className="flex items-center gap-2 border-b border-line px-3 py-2 text-[11px] text-muted">
          <span>{scenarios.length} Szenarien</span>
          <button type="button" className="btn ml-auto" onClick={() => void loadCatalog()} title={directory}>
            neu laden
          </button>
        </div>

        <div className="min-h-0 flex-1 overflow-auto">
          {scenarios.length === 0 ? (
            <Empty>Noch keine Szenarien in scenarios/.</Empty>
          ) : (
            scenarios.map((scenario) => {
              const active = scenario.id === selectedId;
              return (
                <button
                  key={scenario.id}
                  type="button"
                  onClick={() => setSelectedId(scenario.id)}
                  className={`flex w-full flex-col gap-1 border-b border-line/60 px-3 py-2 text-left ${active ? "bg-panel2" : "hover:bg-panel2/60"}`}
                >
                  <span className="flex items-center gap-2">
                    <span className="truncate text-[12.5px] text-fg">{scenario.title}</span>
                    {scenario.error ? <span className="text-[10px] text-err">kaputt</span> : null}
                  </span>
                  <span className="flex items-center gap-2 text-[10.5px] text-muted">
                    <span className="font-mono">{scenario.id}</span>
                    <span>· {scenario.stepCount} Schritte</span>
                    <span>· {scenario.mandantMode}</span>
                  </span>
                </button>
              );
            })
          )}
        </div>

        <div className="max-h-[28vh] shrink-0 overflow-auto border-t border-line">
          <div className="flex items-center gap-2 px-3 py-2 text-[11px] text-muted">
            <span>letzte Läufe</span>
            <button type="button" className="btn ml-auto" onClick={() => void runs.refetch()} disabled={runs.isFetching}>
              ↻
            </button>
          </div>
          {runItems.length === 0 ? (
            <div className="px-3 pb-3 text-[11px] text-muted">Noch keine Läufe.</div>
          ) : (
            runItems.map((item) => (
              <button
                key={item.id}
                type="button"
                onClick={() => {
                  setSelectedId(item.scenarioId);
                  setRunId(item.id);
                  setLive([]);
                  void api.run(item.id).then(setRun).catch(() => undefined);
                }}
                className={`flex w-full items-center gap-2 border-t border-line/60 px-3 py-1.5 text-left text-[11px] ${item.id === runId ? "bg-panel2" : "hover:bg-panel2/60"}`}
              >
                <RunBadge status={item.status} />
                <span className="truncate font-mono text-[10.5px] text-muted">{item.scenarioId}</span>
                <span className="ml-auto shrink-0 text-muted" title={formatDateTime(item.startedAt)}>
                  {relativeTimeAt(item.startedAt, now)}
                </span>
              </button>
            ))
          )}
        </div>
      </aside>

      <section className="min-h-0 flex-1 overflow-auto bg-bg">
        {!selected ? (
          <Empty>Szenario wählen.</Empty>
        ) : (
          <div className="flex flex-col gap-3 p-4">
            <header className="flex flex-col gap-1">
              <div className="flex flex-wrap items-center gap-2">
                <h2 className="text-[15px] font-semibold text-fg">{selected.title}</h2>
                <span className="font-mono text-[11px] text-muted">{selected.id}</span>
                {selected.tags.map((tag) => (
                  <span key={tag} className="rounded border border-line2 bg-panel2 px-1.5 py-[1px] text-[10px] text-muted">
                    {tag}
                  </span>
                ))}
              </div>
              {selected.description ? (
                <p className="max-w-3xl text-[12px] whitespace-pre-wrap text-muted">{selected.description}</p>
              ) : null}
              {selected.error ? <ErrorBox title="Szenario fehlerhaft" detail={selected.error} /> : null}
            </header>

            <div className="flex flex-wrap items-end gap-2 rounded-md border border-line bg-panel p-3">
              <div className="flex w-full flex-col gap-2">
                <div className="flex flex-wrap items-center gap-2 text-[11px] text-muted">
                  <span className="tracking-wide uppercase">Mandant</span>
                  <span className={`rounded border px-1.5 py-[1px] font-mono text-[10px] ${
                    mandantMode === "new" ? "border-accent/40 text-accent" : "border-line2 bg-panel2"
                  }`}>
                    {mandantMode === "new" ? "neu anlegen" : "bestehend"}
                  </span>
                  {mandanten.isLoading ? (
                    <span>Liste lädt …</span>
                  ) : mandanten.error ? (
                    <span className="text-err">Liste nicht ladbar: {mandanten.error.message}</span>
                  ) : (
                    <span title={mandanten.data?.source ?? undefined}>
                      {filteredMandanten.length}/{mandantItems.length} aus{" "}
                      <span className="font-mono">{mandanten.data?.source ?? "?"}</span>
                    </span>
                  )}
                  <button
                    type="button"
                    className="btn ml-auto"
                    onClick={() => void mandanten.refetch()}
                    disabled={mandanten.isFetching}
                    title="Mandantenliste neu laden"
                  >
                    ↻
                  </button>
                </div>

                <input
                  className="input"
                  value={mandantFilter}
                  placeholder="filtern nach Id oder Name"
                  onChange={(event) => setMandantFilter(event.target.value)}
                />

                <div className="max-h-36 overflow-auto rounded border border-line">
                  <button
                    type="button"
                    onClick={() => {
                      setMandantMode("new");
                      setMandant("");
                    }}
                    className={`flex w-full items-center gap-2 border-b border-line/60 px-2 py-1 text-left text-[11.5px] ${
                      mandantMode === "new" ? "bg-panel2 text-fg" : "hover:bg-panel2/60"
                    }`}
                  >
                    <span className="text-accent">+ neu anlegen</span>
                    <span className="text-muted">ohne Slug = szn-&lt;run.short&gt;</span>
                  </button>
                  {filteredMandanten.map((item) => (
                    <button
                      key={item.id}
                      type="button"
                      onClick={() => {
                        setMandantMode("existing");
                        setMandant(item.id);
                        setNewMandantId("");
                      }}
                      className={`flex w-full items-center gap-2 border-b border-line/40 px-2 py-1 text-left text-[11.5px] ${
                        mandantMode === "existing" && mandant === item.id
                          ? "bg-panel2 text-fg"
                          : "hover:bg-panel2/60"
                      }`}
                    >
                      {item.id.startsWith("szn-") ? (
                        <span className="rounded border border-accent/40 px-1 font-mono text-[9.5px] text-accent">szn</span>
                      ) : null}
                      <span className="font-mono">{item.id}</span>
                      {item.name ? <span className="truncate text-muted">{item.name}</span> : null}
                    </button>
                  ))}
                  {!mandanten.isLoading && filteredMandanten.length === 0 ? (
                    <div className="px-2 py-1 text-[11px] text-muted">Kein Treffer.</div>
                  ) : null}
                </div>

                {mandantMode === "new" ? (
                  <label className="flex flex-col gap-1">
                    <span className="text-[10.5px] tracking-wide text-muted uppercase">Slug (optional)</span>
                    <input
                      className="input font-mono"
                      value={newMandantId}
                      placeholder="szn-<run.short>"
                      onChange={(event) => setNewMandantId(event.target.value)}
                    />
                  </label>
                ) : (
                  <div className="text-[10.5px] text-muted">
                    {mandant === "" ? "Kein Mandant gewählt — der Host nimmt die Szenario-Vorlage." : `läuft als ${mandant}`}
                  </div>
                )}

                {existingOnNewScenario ? (
                  <div className="rounded border border-warn/40 bg-warn/10 px-2 py-1 text-[11px] text-warn">
                    Dieses Szenario deklariert <code>mode: new</code>. Gegen einen bestehenden Mandanten läuft es nur
                    idempotent, wenn die Schritte <code>skipIf</code>/<code>verify</code> nutzen (ADR 0004).
                  </div>
                ) : null}
                {planLacksMandantBlock ? (
                  <div className="rounded border border-line2 bg-panel2 px-2 py-1 text-[11px] text-muted">
                    Der Plan enthält keinen Block <code>mandant.anlegen</code> — der Start bleibt möglich, der Mandant
                    muss aber bereits existieren.
                  </div>
                ) : null}
                {slugAlreadyExists ? (
                  <div className="text-[10.5px] text-muted">
                    <code>{newMandantId.trim()}</code> existiert bereits — <code>mandant.anlegen</code> ist idempotent.
                  </div>
                ) : null}
              </div>

              {Object.keys(params).map((name) => (
                <label key={name} className="flex w-[170px] flex-col gap-1">
                  <span className="text-[11px] tracking-wide text-muted uppercase">{name}</span>
                  <input
                    className="input"
                    value={params[name] ?? ""}
                    onChange={(event) => setParams((prev) => ({ ...prev, [name]: event.target.value }))}
                  />
                </label>
              ))}

              <button type="button" className="btn btn-primary" onClick={() => void start()} disabled={busy || Boolean(selected.error)}>
                {busy ? "startet …" : "Lauf starten"}
              </button>

              {run ? (
                <div className="flex gap-2">
                  <CopyButton value={() => api.runArtifact(run.id, "report.json")} label="report.json" />
                  <CopyButton value={() => api.runArtifact(run.id, "junit.xml")} label="junit.xml" />
                  <CopyButton value={() => api.runArtifact(run.id, "run.http")} label="run.http" />
                </div>
              ) : null}
            </div>

            {error ? <ErrorBox title="Fehler" detail={error} /> : null}

            {detail?.plan ? (
              <details className="rounded-md border border-line bg-panel p-3 text-[12px]">
                <summary className="cursor-pointer text-muted">
                  Plan ({detail.plan.length} Bausteine, {detail.scenario.stepCount} Schritte)
                </summary>
                <ul className="mt-2 flex flex-col gap-1">
                  {detail.plan.map((item, index) => (
                    <li key={`${item.name}-${index}`}>
                      <span className="font-mono text-[11px] text-accent">{item.kind}</span>{" "}
                      <span className="text-fg">{item.name}</span>
                      {item.user ? <span className="text-muted"> als {item.user}</span> : null}
                      {item.steps ? (
                        <ul className="ml-4 border-l border-line pl-3">
                          {item.steps.map((child, childIndex) => (
                            <li key={`${child.name}-${childIndex}`} className="text-[11.5px]">
                              <span className="font-mono text-muted">{child.kind}</span> {child.name}
                              {child.when ? <span className="text-muted"> ({child.when})</span> : null}
                            </li>
                          ))}
                        </ul>
                      ) : null}
                    </li>
                  ))}
                </ul>
              </details>
            ) : null}

            {runId && !run ? (
              <div className="rounded-md border border-line bg-panel p-3">
                <div className="flex items-center gap-2 text-[12px]">
                  <Spinner label={`Lauf ${runId} läuft …`} />
                </div>
                <pre className="mt-2 max-h-[220px] overflow-auto font-mono text-[10.5px] text-muted">
                  {live.join("\n") || "warte auf Ereignisse …"}
                </pre>
              </div>
            ) : null}

            {run ? (
              <div className="flex flex-col gap-3">
                <div className="flex flex-wrap items-center gap-2 rounded-md border border-line bg-panel p-3 text-[12px]">
                  <RunBadge status={run.status} />
                  <span className="font-mono text-[11px] text-muted">{run.id}</span>
                  <span className="text-muted">
                    Mandant {run.mandant} <span className="font-mono text-[10.5px]">({run.mandantMode})</span>
                  </span>
                  <span className="text-muted">als {run.user}</span>
                  <span className="ml-auto text-muted">{formatMs(run.durationMs)}</span>
                </div>

                {run.error ? <ErrorBox title="Lauf abgebrochen" detail={run.error} /> : null}

                <StepList steps={steps} />

                <details className="rounded-md border border-line bg-panel p-3 text-[12px]">
                  <summary className="cursor-pointer text-muted">Variablen ({Object.keys(run.variables).length})</summary>
                  <pre className="mt-2 max-h-[260px] overflow-auto font-mono text-[10.5px] text-fg/80">
                    {JSON.stringify(run.variables, null, 2)}
                  </pre>
                </details>
              </div>
            ) : null}
          </div>
        )}
      </section>
    </div>
  );
}

function StepList({ steps }: { steps: StepReport[] }) {
  if (steps.length === 0) return null;

  return (
    <div className="flex flex-col gap-1">
      {steps.map((step) => (
        <StepRow key={`${step.index}-${step.name}`} step={step} depth={0} />
      ))}
    </div>
  );
}

function StepRow({ step, depth }: { step: StepReport; depth: number }) {
  const [open, setOpen] = useState(step.status === "failed");

  const expandable = Boolean(step.error || step.responseBody || step.requestBody || step.verifies.length > 0 || step.children.length > 0);

  return (
    <div className={`rounded border ${step.status === "failed" ? "border-err/40" : "border-line"} bg-panel`}>
      <div className="flex flex-wrap items-center gap-2 px-2 py-1.5 text-[12px]" style={{ marginLeft: depth * 12 }}>
        <span className="w-6 shrink-0 text-right font-mono text-[10.5px] text-muted">{step.index}</span>
        <span className="w-[54px] shrink-0 font-mono text-[10px] tracking-wide text-accent uppercase">{step.kind}</span>
        <span className="truncate text-fg">{step.name}</span>
        <RunBadge status={step.status} />
        {step.statusCode ? <StatusPill status={step.statusCode} /> : null}
        {step.user ? <span className="text-[10.5px] text-muted">als {step.user}</span> : null}
        {step.skipReason ? <span className="text-[10.5px] text-muted">{step.skipReason}</span> : null}
        <span className="ml-auto shrink-0 font-mono text-[10.5px] text-muted">{formatMs(step.durationMs)}</span>
        {expandable ? (
          <button type="button" className="btn" onClick={() => setOpen((value) => !value)}>
            {open ? "−" : "+"}
          </button>
        ) : null}
      </div>

      {open ? (
        <div className="flex flex-col gap-2 border-t border-line/60 px-2 py-2 text-[11.5px]">
          {step.error ? <div className="whitespace-pre-wrap font-mono text-err">{step.error}</div> : null}
          {step.url ? <div className="font-mono text-[10.5px] break-all text-muted">{step.url}</div> : null}
          {Object.keys(step.saved).length > 0 ? (
            <div className="flex flex-wrap gap-2">
              {Object.entries(step.saved).map(([name, value]) => (
                <span key={name} className="rounded border border-line2 bg-panel2 px-1.5 py-[1px] font-mono text-[10.5px]">
                  {name} = {value}
                </span>
              ))}
            </div>
          ) : null}
          {step.verifies.map((verify, index) => (
            <VerifyBox key={`${verify.doc}.${verify.op}-${index}`} verify={verify} />
          ))}
          {step.requestBody ? (
            <details>
              <summary className="cursor-pointer text-muted">Request</summary>
              <pre className="mt-1 max-h-[220px] overflow-auto font-mono text-[10.5px] text-fg/80">{step.requestBody}</pre>
            </details>
          ) : null}
          {step.responseBody ? (
            <details open={Boolean(step.error)}>
              <summary className="cursor-pointer text-muted">Antwort</summary>
              <pre className="mt-1 max-h-[280px] overflow-auto font-mono text-[10.5px] text-fg/80">{step.responseBody}</pre>
            </details>
          ) : null}
        </div>
      ) : null}

      {step.children.length > 0 ? <StepList steps={step.children} /> : null}
    </div>
  );
}

function VerifyBox({ verify }: { verify: VerifyReport }) {
  return (
    <div className={`rounded border p-2 ${verify.status === "ok" ? "border-line2" : "border-err/40 bg-err/5"}`}>
      <div className="flex flex-wrap items-center gap-2 text-[11px]">
        <span className="font-mono text-[10px] tracking-wide text-muted uppercase">verify</span>
        <span className="font-mono text-[11px] text-fg">
          {verify.doc}.{verify.op}
        </span>
        <RunBadge status={verify.status} />
        {verify.statusCode ? <span className="font-mono text-[10.5px] text-muted">HTTP {verify.statusCode}</span> : null}
        <span className="text-[10.5px] text-muted">
          {verify.attempts} Versuch(e), {formatMs(verify.durationMs)}
        </span>
      </div>

      {verify.asserts.length > 0 ? (
        <table className="mt-1 w-full table-fixed text-left text-[10.5px]">
          <tbody>
            {verify.asserts.map((assert, index) => (
              <tr key={`${assert.path}-${index}`} className="border-t border-line/40">
                <td className="w-[26px] py-[2px]">{assert.passed ? <span className="text-ok">✓</span> : <span className="text-err">✗</span>}</td>
                <td className="w-[42%] truncate py-[2px] font-mono text-fg/80">{assert.path}</td>
                <td className="w-[27%] truncate py-[2px] font-mono text-muted">erw. {assert.expected ?? "–"}</td>
                <td className={`truncate py-[2px] font-mono ${assert.passed ? "text-muted" : "text-err"}`}>ist {assert.actual ?? "–"}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : null}

      {verify.error && verify.status !== "ok" ? (
        <div className="mt-1 whitespace-pre-wrap font-mono text-[10.5px] text-err">{verify.error}</div>
      ) : null}
    </div>
  );
}
