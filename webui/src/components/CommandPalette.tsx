import { useEffect, useMemo, useRef, useState } from "react";
import type { Operation } from "../lib/api";
import { useOperations } from "../lib/hooks";
import { sortOperations } from "../lib/workbench";
import { MethodBadge } from "./atoms";

export function CommandPalette({
  open,
  onClose,
  onSelect,
}: {
  open: boolean;
  onClose: () => void;
  onSelect: (operation: Operation) => void;
}) {
  const operations = useOperations();
  const [text, setText] = useState("");
  const [index, setIndex] = useState(0);
  const inputRef = useRef<HTMLInputElement | null>(null);

  useEffect(() => {
    if (open) {
      setText("");
      setIndex(0);
      window.setTimeout(() => inputRef.current?.focus(), 10);
    }
  }, [open]);

  const hits = useMemo(() => {
    const all = sortOperations(operations.data?.items ?? []);
    const needle = text.trim().toLowerCase();

    if (!needle) return all.slice(0, 12);

    return all
      .filter(
        (operation) =>
          operation.operationId.toLowerCase().includes(needle) ||
          operation.path.toLowerCase().includes(needle) ||
          operation.docShort.toLowerCase().includes(needle) ||
          operation.tags.some((tag) => tag.toLowerCase().includes(needle))
      )
      .slice(0, 40);
  }, [operations.data, text]);

  if (!open) return null;

  function choose(operation: Operation | undefined) {
    if (!operation) return;
    onSelect(operation);
    onClose();
  }

  return (
    <div
      className="fixed inset-0 z-50 flex items-start justify-center bg-black/60 pt-[12vh]"
      onClick={onClose}
      role="presentation"
    >
      <div
        className="w-[min(720px,92vw)] overflow-hidden rounded-lg border border-line2 bg-panel shadow-2xl"
        onClick={(event) => event.stopPropagation()}
      >
        <input
          ref={inputRef}
          className="w-full border-b border-line bg-transparent px-4 py-3 text-[13px] outline-none"
          placeholder="Operation suchen — operationId, Pfad, Doc, Tag …"
          value={text}
          onChange={(event) => {
            setText(event.target.value);
            setIndex(0);
          }}
          onKeyDown={(event) => {
            if (event.key === "Escape") onClose();
            if (event.key === "ArrowDown") {
              event.preventDefault();
              setIndex((value) => Math.min(hits.length - 1, value + 1));
            }
            if (event.key === "ArrowUp") {
              event.preventDefault();
              setIndex((value) => Math.max(0, value - 1));
            }
            if (event.key === "Enter") {
              event.preventDefault();
              choose(hits[index]);
            }
          }}
        />

        <div className="max-h-[52vh] overflow-auto">
          {hits.length === 0 ? (
            <div className="p-4 text-[12px] text-muted">Nichts gefunden.</div>
          ) : (
            hits.map((operation, position) => (
              <button
                key={operation.key}
                type="button"
                onMouseEnter={() => setIndex(position)}
                onClick={() => choose(operation)}
                className={`flex w-full items-center gap-2 px-3 py-1.5 text-left ${
                  position === index ? "bg-panel2" : ""
                }`}
              >
                <MethodBadge method={operation.method} />
                <span className="min-w-0 flex-1">
                  <span className="block truncate font-mono text-[11.5px]">{operation.path}</span>
                  <span className="block truncate text-[10.5px] text-muted">{operation.operationId}</span>
                </span>
                <span className="shrink-0 text-[10.5px] text-muted">{operation.docShort}</span>
              </button>
            ))
          )}
        </div>

        <div className="flex items-center gap-3 border-t border-line px-3 py-1.5 text-[10.5px] text-muted">
          <span>↑↓ wählen</span>
          <span>↵ im Explorer öffnen</span>
          <span>esc schließen</span>
        </div>
      </div>
    </div>
  );
}
