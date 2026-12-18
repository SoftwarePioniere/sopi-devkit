import { useMemo } from "react";
import { tryParseJson } from "../lib/schema";

/**
 * Body-Editor: Textarea mit Zeilennummern, JSON-Prüfung und „Formatieren".
 * Bewusst ohne Monaco (ADR 0010): der Body eines Dev-Calls ist meist unter 50 Zeilen,
 * dafür wäre ein 1-MB-Editor-Paket im Bundle zu teuer.
 */
export function JsonEditor({
  value,
  onChange,
  rows = 14,
  placeholder,
}: {
  value: string;
  onChange: (next: string) => void;
  rows?: number;
  placeholder?: string;
}) {
  const check = useMemo(() => {
    if (!value.trim()) return { ok: true as const };
    return tryParseJson(value);
  }, [value]);

  const lineCount = value.split("\n").length;

  function format() {
    const parsed = tryParseJson(value);
    if (parsed.ok) onChange(JSON.stringify(parsed.value, null, 2));
  }

  return (
    <div className="flex flex-col gap-1">
      <div className="relative flex overflow-hidden rounded-md border border-line2 bg-bg focus-within:border-accent">
        <div
          className="select-none border-r border-line bg-panel px-2 py-2 text-right font-mono text-[11px] leading-[1.45] text-muted/60"
          aria-hidden
        >
          {Array.from({ length: Math.max(lineCount, rows) }, (_, index) => (
            <div key={index}>{index + 1}</div>
          ))}
        </div>
        <textarea
          className="code min-h-[80px] w-full resize-y bg-transparent px-3 py-2 text-[11.5px] leading-[1.45] text-fg outline-none"
          rows={rows}
          spellCheck={false}
          value={value}
          placeholder={placeholder}
          onChange={(event) => onChange(event.target.value)}
        />
      </div>
      <div className="flex items-center justify-between text-[11px]">
        <span className={check.ok ? "text-muted" : "text-err truncate"}>
          {check.ok ? `${value.length} Zeichen` : `JSON ungültig: ${check.error}`}
        </span>
        <div className="flex gap-2">
          <button type="button" className="btn" onClick={format} disabled={!check.ok || !value.trim()}>
            Formatieren
          </button>
          <button type="button" className="btn" onClick={() => onChange("")} disabled={!value}>
            Leeren
          </button>
        </div>
      </div>
    </div>
  );
}
