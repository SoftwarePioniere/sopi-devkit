import { useEffect, useMemo, useState, useSyncExternalStore } from "react";
import type { CallResult } from "../lib/api";
import { api } from "../lib/api";
import { formatBytes, formatDateTime, formatMs, shortUrl, toCurl } from "../lib/format";
import { copiedJsonStore, copyJson, rootPath } from "../lib/values";
import { CopyButton, ErrorBox, StatusPill } from "./atoms";
import { JsonTree, type JsonSelection } from "./JsonView";

type Tab = "response" | "raw" | "request";

type ParsedBody = { ok: true; value: unknown } | { ok: false; error: string };

function parseBody(text?: string | null): ParsedBody {
  if (text === null || text === undefined || text === "") return { ok: false, error: "Kein Body" };

  try {
    return { ok: true, value: JSON.parse(text) as unknown };
  } catch {
    return { ok: false, error: "Antwort ist kein JSON" };
  }
}

export function ResponseView({ call, onReplay }: { call: CallResult; onReplay?: () => void }) {
  const [tab, setTab] = useState<Tab>("response");
  const [saving, setSaving] = useState(false);
  const [selected, setSelected] = useState<JsonSelection | null>(null);
  const [copied, setCopied] = useState<string | null>(null);
  const stored = useSyncExternalStore(copiedJsonStore.subscribe, copiedJsonStore.getSnapshot);

  const parsed = useMemo(() => parseBody(call.responseBody), [call.responseBody]);
  const copyBlocked = call.truncated
    ? "Antwort gekürzt — nicht kopierbar"
    : parsed.ok
      ? null
      : parsed.error === "Kein Body"
        ? "Keine Antwort — nichts zu kopieren"
        : "Antwort ist kein JSON — nicht kopierbar";

  // Markierung gehört zur aktuellen Antwort; der Werte-Speicher bleibt (ADR 0020).
  useEffect(() => {
    setSelected(null);
    setCopied(null);
  }, [call.id]);

  function copySelection() {
    if (copyBlocked || !parsed.ok) return;

    const target = selected ?? { path: rootPath, value: parsed.value };
    copyJson({
      value: target.value,
      name: target.name,
      path: target.path,
      sourceCallId: call.id,
      sourceKey: call.operationId ? `${call.doc ?? "?"}.${call.operationId}` : call.key,
      copiedAt: new Date().toISOString(),
    });
    setCopied(target.path);
    window.setTimeout(() => setCopied(null), 3000);
  }

  async function saveHttp() {
    setSaving(true);
    try {
      const text = await api.callAsHttp(call.id);
      const blob = new Blob([text], { type: "text/plain;charset=utf-8" });
      const url = URL.createObjectURL(blob);
      const anchor = document.createElement("a");
      anchor.href = url;
      anchor.download = `${(call.key || "call").replace(/[^\w.-]+/g, "-")}.http`;
      anchor.click();
      URL.revokeObjectURL(url);
    } finally {
      setSaving(false);
    }
  }

  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <div className="flex flex-wrap items-center gap-2 border-b border-line px-3 py-2">
        <StatusPill status={call.status} />
        <span className="font-mono text-[11px] text-muted">{call.method}</span>
        <span className="max-w-[46ch] truncate font-mono text-[11px] text-fg/80" title={call.url}>
          {shortUrl(call.url)}
        </span>
        <span className="chip">{formatMs(call.durationMs)}</span>
        <span className="chip">{formatBytes(call.responseBody?.length ?? 0)}</span>
        <span className="chip" title="Benutzer und Mandant dieses Calls">
          als {call.user}
          {call.mandant ? ` @ ${call.mandant}` : ""}
        </span>

        <div className="ml-auto flex items-center gap-1.5">
          <button
            type="button"
            className="btn"
            onClick={copySelection}
            disabled={Boolean(copyBlocked)}
            title={copyBlocked ?? "Markierten Knoten als JSON in den Werte-Speicher legen"}
          >
            {selected ? "Auswahl kopieren" : "Ganze Antwort kopieren"}
          </button>
          <CopyButton value={call.responseBody ?? ""} label="Body kopieren" />
          <CopyButton value={() => toCurl(call)} label="cURL" />
          <button type="button" className="btn" onClick={saveHttp} disabled={saving}>
            {saving ? "…" : ".http"}
          </button>
          {onReplay ? (
            <button type="button" className="btn" onClick={onReplay}>
              ↻ Erneut
            </button>
          ) : null}
        </div>
      </div>

      <div className="flex flex-wrap items-center gap-2 border-b border-line px-3 py-1 text-[10.5px] text-muted">
        {copyBlocked ? <span className="text-warn">{copyBlocked}</span> : null}
        {copied ? (
          <span className="text-ok">
            ✓ JSON kopiert: <span className="font-mono">{copied}</span>
          </span>
        ) : null}
        {stored ? (
          <span className="flex flex-wrap items-center gap-1.5">
            <span>Werte-Speicher:</span>
            <span className="font-mono text-fg/80" title={stored.path}>
              {stored.path}
            </span>
            <span>aus {stored.sourceKey}</span>
            <span>· {formatDateTime(stored.copiedAt)}</span>
          </span>
        ) : (
          <span>Werte-Speicher leer — einen Knoten markieren und kopieren.</span>
        )}
      </div>

      <div className="flex items-center gap-1 border-b border-line px-3 py-1.5">
        {(
          [
            ["response", "Antwort"],
            ["raw", "Roh"],
            ["request", "Anfrage"],
          ] as [Tab, string][]
        ).map(([key, label]) => (
          <button
            key={key}
            type="button"
            onClick={() => setTab(key)}
            className={`rounded px-2 py-1 text-[11.5px] ${tab === key ? "bg-panel2 text-fg" : "text-muted hover:text-fg"}`}
          >
            {label}
          </button>
        ))}
        {call.truncated ? <span className="ml-2 text-[11px] text-warn">Antwort gekürzt</span> : null}
      </div>

      <div className="min-h-0 flex-1 overflow-auto">
        {call.error ? (
          <div className="p-3">
            <ErrorBox title="Kein Transport" detail={call.error} />
          </div>
        ) : tab === "response" ? (
          <JsonTree
            text={call.responseBody}
            selectedPath={selected?.path ?? null}
            onSelect={copyBlocked ? undefined : setSelected}
          />
        ) : tab === "raw" ? (
          <pre className="p-3 font-mono text-[11.5px] whitespace-pre-wrap break-all">{call.responseBody ?? ""}</pre>
        ) : (
          <RequestEcho call={call} />
        )}
      </div>
    </div>
  );
}

function RequestEcho({ call }: { call: CallResult }) {
  return (
    <div className="flex flex-col gap-3 p-3 font-mono text-[11.5px]">
      <div>
        <div className="mb-1 text-muted">URL</div>
        <div className="break-all">
          {call.method} {call.url}
        </div>
      </div>
      <div>
        <div className="mb-1 text-muted">Header</div>
        <div className="flex flex-col gap-0.5">
          {Object.entries(call.requestHeaders).map(([name, value]) => (
            <div key={name} className="break-all">
              <span className="json-key">{name}:</span> <span className="json-string">{value}</span>
            </div>
          ))}
        </div>
      </div>
      <div>
        <div className="mb-1 text-muted">Body</div>
        {call.requestBody ? <JsonTree text={call.requestBody} /> : <span className="text-muted">—</span>}
      </div>
    </div>
  );
}
