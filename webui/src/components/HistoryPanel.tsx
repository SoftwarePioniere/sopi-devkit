import { useMemo, useState } from "react";
import type { CallResult, CallSource } from "../lib/api";
import { diffJson, formatDateTime, formatMs, shortUrl } from "../lib/format";
import { useCalls, useClearCalls } from "../lib/hooks";
import { callSourceChips, filterCalls } from "../lib/workbench";
import { CopyButton, Empty, ErrorBox, MethodBadge, Spinner, StatusPill, SystemBadge } from "./atoms";
import { ResponseView } from "./ResponseView";

export function HistoryPanel() {
  const calls = useCalls(1000);
  const clearCalls = useClearCalls();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [picked, setPicked] = useState<string[]>([]);
  const [diff, setDiff] = useState<{ left: CallResult; right: CallResult } | null>(null);
  const [text, setText] = useState("");
  const [source, setSource] = useState<CallSource>("all");
  const [info, setInfo] = useState<string | null>(null);

  const items = calls.data ?? [];

  const counts = useMemo<Record<CallSource, number>>(() => {
    const system = items.filter((call) => call.system === true).length;
    return { all: items.length, manual: items.length - system, system };
  }, [items]);

  const filtered = useMemo(() => filterCalls(items, text, source), [items, text, source]);

  const selected = filtered.find((call) => call.id === selectedId) ?? filtered[0] ?? null;

  function togglePick(id: string) {
    setPicked((prev) => {
      if (prev.includes(id)) return prev.filter((value) => value !== id);
      return [...prev, id].slice(-2);
    });
  }

  function compare() {
    const left = items.find((call) => call.id === picked[0]);
    const right = items.find((call) => call.id === picked[1]);
    if (left && right) setDiff({ left, right });
  }

  function clear() {
    setInfo(null);
    clearCalls.mutate(undefined, {
      onSuccess: (result) => {
        setSelectedId(null);
        setPicked([]);
        setDiff(null);
        setText("");
        setSource("all");
        setInfo(result.removed === 0 ? "keine Calls" : `${result.removed} Calls gelöscht`);
      },
    });
  }

  if (calls.isLoading) return <Spinner label="History lädt …" />;

  return (
    <div className="flex h-full min-h-0 flex-col lg:flex-row">
      <aside className="flex max-h-[45vh] w-full shrink-0 flex-col border-b border-line bg-panel lg:max-h-none lg:w-[400px] lg:border-r lg:border-b-0">
        <div className="flex flex-col gap-2 border-b border-line p-3">
          <div className="flex gap-2">
            <input
              className="input"
              placeholder="Filtern: Pfad, Status, operationId"
              value={text}
              onChange={(event) => setText(event.target.value)}
            />
            <button type="button" className="btn" onClick={clear} disabled={clearCalls.isPending}>
              {clearCalls.isPending ? "leert …" : "leeren"}
            </button>
          </div>
          <div className="flex flex-wrap gap-1">
            {callSourceChips.map((entry) => (
              <button
                key={entry.key}
                type="button"
                onClick={() => setSource(entry.key)}
                aria-pressed={source === entry.key}
                title={entry.title}
                className={`chip ${source === entry.key ? "border-accent text-fg" : "hover:text-fg"}`}
              >
                {entry.label}
                <span className="text-muted/60">{counts[entry.key]}</span>
              </button>
            ))}
          </div>
          <div className="flex items-center gap-2 text-[11px] text-muted">
            <span>
              {filtered.length} von {items.length} Calls
            </span>
            {info ? <span className="text-accent">{info}</span> : null}
            <button type="button" className="btn ml-auto" onClick={compare} disabled={picked.length !== 2}>
              Vergleichen ({picked.length}/2)
            </button>
          </div>
          {clearCalls.error ? <ErrorBox title="Leeren fehlgeschlagen" detail={clearCalls.error.message} /> : null}
        </div>

        <div className="min-h-0 flex-1 overflow-auto">
          {items.length === 0 ? (
            <Empty>Noch keine Calls. Im Explorer eine Operation ausführen.</Empty>
          ) : filtered.length === 0 ? (
            <Empty>Keine Calls in dieser Auswahl.</Empty>
          ) : (
            filtered.map((call) => {
              const active = selected?.id === call.id;
              return (
                <div
                  key={call.id}
                  className={`flex items-start gap-2 border-b border-line/60 px-2 py-1.5 ${active ? "bg-panel2" : "hover:bg-panel2/60"}`}
                >
                  <input
                    type="checkbox"
                    className="mt-1"
                    checked={picked.includes(call.id)}
                    onChange={() => togglePick(call.id)}
                    title="Für den Vergleich auswählen"
                  />
                  <button type="button" className="flex min-w-0 flex-1 items-start gap-2 text-left" onClick={() => setSelectedId(call.id)}>
                    <MethodBadge method={call.method} />
                    <span className="min-w-0 flex-1">
                      <span className="flex items-center gap-2">
                        <StatusPill status={call.status} />
                        {call.system ? <SystemBadge /> : null}
                        <span className="truncate font-mono text-[11px]">{shortUrl(call.url)}</span>
                      </span>
                      <span className="block truncate text-[11px] text-muted">
                        {formatDateTime(call.timestamp)} · {formatMs(call.durationMs)} · {call.user}
                        {call.mandant ? ` @ ${call.mandant}` : ""}
                      </span>
                    </span>
                  </button>
                </div>
              );
            })
          )}
        </div>
      </aside>

      <section className="min-w-0 flex-1">
        {diff ? (
          <DiffView left={diff.left} right={diff.right} onClose={() => setDiff(null)} />
        ) : selected ? (
          <div className="flex h-full min-h-0 flex-col">
            <div className="flex flex-wrap items-center gap-2 border-b border-line px-3 py-2 text-[11px] text-muted">
              <span className="chip">
                {selected.doc}.{selected.operationId}
              </span>
              {selected.system ? <SystemBadge /> : null}
              <span>{formatDateTime(selected.timestamp)}</span>
              <CopyButton className="ml-auto" value={selected.responseBody ?? ""} label="Body kopieren" />
            </div>
            <ResponseView call={selected} />
          </div>
        ) : (
          <Empty>Call auswählen.</Empty>
        )}
      </section>
    </div>
  );
}

function DiffView({ left, right, onClose }: { left: CallResult; right: CallResult; onClose: () => void }) {
  const entries = useMemo(() => {
    try {
      return diffJson(JSON.parse(left.responseBody ?? "null"), JSON.parse(right.responseBody ?? "null"));
    } catch {
      return [{ path: "$", kind: "changed" as const, left: "kein JSON", right: "kein JSON" }];
    }
  }, [left, right]);

  return (
    <div className="flex h-full min-h-0 flex-col">
      <div className="flex items-center gap-2 border-b border-line px-3 py-2 text-[11px]">
        <span className="font-semibold">Diff</span>
        <span className="chip">{formatDateTime(left.timestamp)}</span>
        <span className="text-muted">→</span>
        <span className="chip">{formatDateTime(right.timestamp)}</span>
        <span className="text-muted">{entries.length} Unterschiede</span>
        <button type="button" className="btn ml-auto" onClick={onClose}>
          schließen
        </button>
      </div>
      <div className="min-h-0 flex-1 overflow-auto p-3 font-mono text-[11.5px]">
        {entries.length === 0 ? (
          <div className="text-muted">Antworten sind identisch.</div>
        ) : (
          entries.map((entry, index) => (
            <div key={`${entry.path}-${index}`} className="border-b border-line/50 py-1">
              <div className="flex items-center gap-2">
                <span
                  className={
                    entry.kind === "added" ? "text-ok" : entry.kind === "removed" ? "text-err" : "text-warn"
                  }
                >
                  {entry.kind === "added" ? "+" : entry.kind === "removed" ? "−" : "~"}
                </span>
                <span className="json-key">{entry.path}</span>
              </div>
              {entry.kind !== "added" ? (
                <div className="pl-5 text-err/90 break-all">alt: {JSON.stringify(entry.left)}</div>
              ) : null}
              {entry.kind !== "removed" ? (
                <div className="pl-5 text-ok/90 break-all">neu: {JSON.stringify(entry.right)}</div>
              ) : null}
            </div>
          ))
        )}
      </div>
    </div>
  );
}
