import { useMemo, useState } from "react";
import { ApiReferenceReact } from "@scalar/api-reference-react";
// Scalar bringt sein Stylesheet nicht selbst mit — ohne diese Zeile rendert die Doku unformatiert.
import "@scalar/api-reference-react/style.css";
import type { Operation } from "../lib/api";
import { useDoc, useDocs, useOperations, useRefreshDocs } from "../lib/hooks";
import { Spinner } from "./atoms";

/**
 * Doku-Ansicht auf Basis von Scalar. Ausführen passiert bewusst im Explorer
 * (ein Token-/Header-Pfad, eine History) — von hier springt man mit einem Klick dorthin.
 */
export function DocsPanel({ onOpenOperation }: { onOpenOperation: (operation: Operation) => void }) {
  const docs = useDocs();
  const refresh = useRefreshDocs();
  const [selected, setSelected] = useState<string>("");
  const [text, setText] = useState("");

  const items = docs.data?.items ?? [];
  const active = selected || items[0]?.short || "";
  const doc = useDoc(active || undefined);
  const operations = useOperations();

  const hits = useMemo(() => {
    const needle = text.trim().toLowerCase();
    if (!needle) return [];

    return (operations.data?.items ?? [])
      .filter(
        (operation) =>
          operation.operationId.toLowerCase().includes(needle) ||
          operation.path.toLowerCase().includes(needle)
      )
      .slice(0, 8);
  }, [operations.data, text]);

  const configuration = useMemo(
    () => ({
      content: doc.data as Record<string, unknown>,
      hideClientButton: true,
      showDeveloperTools: "never" as const,
      withDefaultFonts: false,
      darkMode: true,
      theme: "moon" as const,
      defaultOpenFirstTag: true,
      documentDownloadType: "json" as const,
      showSidebar: true,
    }),
    [doc.data]
  );

  return (
    <div className="flex h-full min-h-0 flex-col">
      <div className="flex flex-wrap items-center gap-2 border-b border-line bg-panel px-3 py-2">
        <select
          className="input max-w-[240px]"
          value={active}
          onChange={(event) => setSelected(event.target.value)}
        >
          {items.map((info) => (
            <option key={info.name} value={info.short}>
              {info.short}
              {info.cached ? " ·" : ""}
            </option>
          ))}
        </select>

        <div className="relative">
          <input
            className="input w-[260px]"
            placeholder="Operation suchen und im Explorer öffnen …"
            value={text}
            onChange={(event) => setText(event.target.value)}
          />
          {hits.length > 0 ? (
            <div className="absolute top-full left-0 z-20 mt-1 w-[420px] overflow-hidden rounded-md border border-line bg-panel2 shadow-xl">
              {hits.map((operation) => (
                <button
                  key={operation.key}
                  type="button"
                  className="flex w-full items-center gap-2 px-2 py-1.5 text-left text-[11.5px] hover:bg-panel"
                  onClick={() => {
                    onOpenOperation(operation);
                    setText("");
                  }}
                >
                  <span className="w-12 shrink-0 font-mono text-[10px] text-accent">{operation.method}</span>
                  <span className="truncate font-mono">{operation.path}</span>
                  <span className="ml-auto shrink-0 text-muted">{operation.docShort}</span>
                </button>
              ))}
            </div>
          ) : null}
        </div>

        <button
          type="button"
          className="btn ml-auto"
          onClick={() => void refresh.mutateAsync()}
          disabled={refresh.isPending}
          title="Alle -v2-Dokumente neu von der API holen und cachen"
        >
          {refresh.isPending ? "lädt …" : "Docs neu laden"}
        </button>
        {active ? (
          <a className="btn" href={`/api/openapi/docs/${active}`} target="_blank" rel="noreferrer">
            OpenAPI-JSON ↗
          </a>
        ) : null}
      </div>

      <div className="min-h-0 flex-1 overflow-auto">
        {doc.isLoading ? (
          <div className="p-4">
            <Spinner label="Dokument lädt …" />
          </div>
        ) : doc.error ? (
          <div className="p-4 text-[12px] text-err">{doc.error.message}</div>
        ) : doc.data ? (
          <div className="scalar-host">
            <ApiReferenceReact key={active} configuration={configuration} />
          </div>
        ) : (
          <div className="p-4 text-[12px] text-muted">Kein Dokument gewählt.</div>
        )}
      </div>
    </div>
  );
}
