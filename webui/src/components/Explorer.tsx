import { useEffect, useMemo, useRef, useState } from "react";
import type { Operation } from "../lib/api";
import { useOperations } from "../lib/hooks";
import { activateTab, closeTab, emptyTabs, openTab, sortOperations } from "../lib/workbench";
import { Empty, MethodBadge, Spinner } from "./atoms";
import { OperationDetail } from "./OperationDetail";

const METHODS = ["GET", "POST", "PUT", "PATCH", "DELETE"] as const;

/** Öffnen-Wunsch aus Palette oder Doku (ADR 0036): der Explorer fokussiert den Tab. */
export type OpenRequest = { operation: Operation; stamp: number };

export function Explorer({ request }: { request: OpenRequest | null }) {
  const operations = useOperations();
  const [text, setText] = useState("");
  const [doc, setDoc] = useState<string>("");
  const [methods, setMethods] = useState<Set<string>>(new Set());
  const [tabs, setTabs] = useState(emptyTabs);
  const searchRef = useRef<HTMLInputElement | null>(null);

  useEffect(() => {
    function onKey(event: KeyboardEvent) {
      const target = event.target as HTMLElement | null;
      const inField = target?.tagName === "INPUT" || target?.tagName === "TEXTAREA" || target?.tagName === "SELECT";

      if (event.key === "/" && !inField) {
        event.preventDefault();
        searchRef.current?.focus();
      }
    }

    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  // Öffnen aus Palette und Doku: ein bereits offener Tab wird nur fokussiert (ADR 0036 Punkt 1).
  useEffect(() => {
    if (!request) return;
    setTabs((prev) => openTab(prev, request.operation.key));
  }, [request]);

  const all = useMemo(() => sortOperations(operations.data?.items ?? []), [operations.data]);

  const byKey = useMemo(() => new Map(all.map((operation) => [operation.key, operation])), [all]);

  const docs = useMemo(() => {
    const map = new Map<string, { short: string; count: number }>();
    for (const operation of all) {
      const entry = map.get(operation.docShort) ?? { short: operation.docShort, count: 0 };
      entry.count += 1;
      map.set(operation.docShort, entry);
    }
    return [...map.values()].sort((a, b) => a.short.localeCompare(b.short));
  }, [all]);

  /** operationIds sind nur pro Doku eindeutig — bei Mehrdeutigkeit zeigt der Tab die Doku mit. */
  const ambiguousIds = useMemo(() => {
    const counts = new Map<string, number>();
    for (const operation of all) counts.set(operation.operationId, (counts.get(operation.operationId) ?? 0) + 1);
    return new Set([...counts.entries()].filter(([, count]) => count > 1).map(([id]) => id));
  }, [all]);

  const filtered = useMemo(() => {
    const needle = text.trim().toLowerCase();

    return all.filter((operation) => {
      if (doc && operation.docShort !== doc) return false;
      if (methods.size > 0 && !methods.has(operation.method)) return false;
      if (!needle) return true;

      return (
        operation.operationId.toLowerCase().includes(needle) ||
        operation.path.toLowerCase().includes(needle) ||
        (operation.summary ?? "").toLowerCase().includes(needle) ||
        operation.tags.some((tag) => tag.toLowerCase().includes(needle))
      );
    });
  }, [all, doc, methods, text]);

  const openOperations = tabs.keys
    .map((key) => byKey.get(key) ?? (request?.operation.key === key ? request.operation : undefined))
    .filter((operation): operation is Operation => operation !== undefined);

  const activeOperation = openOperations.find((operation) => operation.key === tabs.active) ?? null;

  function openTabs(operation: Operation) {
    setTabs((prev) => openTab(prev, operation.key));
  }

  function move(delta: number) {
    if (filtered.length === 0) return;

    const index = activeOperation ? filtered.findIndex((operation) => operation.key === activeOperation.key) : -1;
    const next = Math.min(filtered.length - 1, Math.max(0, index + delta));
    openTabs(filtered[next]);
  }

  function toggleMethod(method: string) {
    setMethods((prev) => {
      const next = new Set(prev);
      if (next.has(method)) next.delete(method);
      else next.add(method);
      return next;
    });
  }

  return (
    <div className="flex h-full min-h-0 flex-col lg:flex-row">
      <aside className="flex max-h-[45vh] w-full shrink-0 flex-col border-b border-line bg-panel lg:max-h-none lg:w-[360px] lg:border-r lg:border-b-0">
        <div className="flex flex-col gap-2 border-b border-line p-3">
          <input
            ref={searchRef}
            className="input"
            placeholder="Suchen: operationId, Pfad, Tag   ( / )"
            value={text}
            onChange={(event) => setText(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === "ArrowDown") {
                event.preventDefault();
                move(1);
              }
              if (event.key === "ArrowUp") {
                event.preventDefault();
                move(-1);
              }
              if (event.key === "Escape") {
                setText("");
                event.currentTarget.blur();
              }
            }}
          />

          <div className="flex flex-wrap gap-1">
            <button
              type="button"
              onClick={() => setDoc("")}
              className={`chip ${doc === "" ? "border-accent text-fg" : "hover:text-fg"}`}
            >
              alle Docs
            </button>
            {docs.map((entry) => (
              <button
                key={entry.short}
                type="button"
                onClick={() => setDoc(doc === entry.short ? "" : entry.short)}
                className={`chip ${doc === entry.short ? "border-accent text-fg" : "hover:text-fg"}`}
                title={`${entry.count} Operationen`}
              >
                {entry.short}
                <span className="text-muted/60">{entry.count}</span>
              </button>
            ))}
          </div>

          <div className="flex gap-1">
            {METHODS.map((method) => (
              <button
                key={method}
                type="button"
                onClick={() => toggleMethod(method)}
                className={`rounded border px-1.5 py-[1px] font-mono text-[10px] ${
                  methods.has(method) ? "border-accent text-fg" : "border-line2 text-muted hover:text-fg"
                }`}
              >
                {method}
              </button>
            ))}
            <span className="ml-auto self-center text-[11px] text-muted">
              {filtered.length}/{all.length}
            </span>
          </div>
        </div>

        <div className="min-h-0 flex-1 overflow-auto">
          {operations.isLoading ? (
            <div className="p-3">
              <Spinner label="Operationen werden indexiert …" />
            </div>
          ) : operations.error ? (
            <div className="p-3 text-[12px] text-err">{String(operations.error.message)}</div>
          ) : filtered.length === 0 ? (
            <Empty>Keine Operation passt — Doc-Facette oder Methodenfilter prüfen.</Empty>
          ) : (
            filtered.map((operation) => {
              const active = operation.key === activeOperation?.key;
              return (
                <button
                  key={operation.key}
                  type="button"
                  onClick={() => openTabs(operation)}
                  className={`flex w-full items-start gap-2 border-b border-line/60 px-3 py-2 text-left ${
                    active ? "bg-panel2" : "hover:bg-panel2/60"
                  }`}
                >
                  <MethodBadge method={operation.method} />
                  <span className="min-w-0 flex-1">
                    <span className="block truncate font-mono text-[11.5px]">{operation.path}</span>
                    <span className="block truncate text-[11px] text-muted">
                      {operation.operationId}
                      <span className="text-muted/50"> · {operation.docShort}</span>
                    </span>
                  </span>
                </button>
              );
            })
          )}
        </div>
      </aside>

      <section className="flex min-w-0 flex-1 flex-col bg-bg">
        {openOperations.length > 0 ? (
          <div className="flex shrink-0 items-center gap-1 overflow-x-auto border-b border-line bg-panel px-2 py-1">
            {openOperations.map((operation) => {
              const active = operation.key === tabs.active;
              return (
                <div
                  key={operation.key}
                  className={`flex shrink-0 items-center gap-1 rounded border px-1.5 py-[2px] ${
                    active ? "border-accent bg-panel2 text-fg" : "border-line2 text-muted hover:text-fg"
                  }`}
                >
                  <button
                    type="button"
                    onClick={() => setTabs((prev) => activateTab(prev, operation.key))}
                    className="flex items-center gap-1.5"
                    title={`${operation.docShort}.${operation.operationId}`}
                  >
                    <MethodBadge method={operation.method} />
                    <span className="font-mono text-[11px]">{operation.operationId}</span>
                    {ambiguousIds.has(operation.operationId) ? (
                      <span className="text-[10px] text-muted">{operation.docShort}</span>
                    ) : null}
                  </button>
                  <button
                    type="button"
                    onClick={() => setTabs((prev) => closeTab(prev, operation.key))}
                    className="px-1 text-[12px] leading-none text-muted hover:text-err"
                    title="Tab schließen"
                  >
                    ×
                  </button>
                </div>
              );
            })}
          </div>
        ) : null}

        {openOperations.length === 0 ? (
          <Empty>
            <div className="max-w-[46ch] space-y-2">
              <div className="text-[13px] text-fg">Operation wählen</div>
              <div>
                Alle <span className="text-fg">-v2</span>-Operationen sind hier ohne Import durchsuchbar. Suche mit{" "}
                <kbd className="rounded border border-line2 px-1">/</kbd>, alles durchsuchen mit{" "}
                <kbd className="rounded border border-line2 px-1">⌘K</kbd>.
              </div>
            </div>
          </Empty>
        ) : (
          openOperations.map((operation) => {
            const active = operation.key === tabs.active;
            return (
              <div key={operation.key} className="min-h-0 flex-1" style={{ display: active ? "block" : "none" }}>
                <OperationDetail operation={operation} active={active} />
              </div>
            );
          })
        )}
      </section>
    </div>
  );
}