import { memo, useState, type ReactNode } from "react";
import { childPath, rootPath } from "../lib/values";

export type JsonSelection = { path: string; name?: string; value: unknown };

type SelectProps = {
  selectedPath?: string | null;
  onSelect?: (selection: JsonSelection) => void;
};

type JsonViewProps = SelectProps & {
  value: unknown;
  /** Anzeigename: Objekt-Key oder Array-Index. */
  name?: string;
  /** Feldname für den Speicher — nur bei Objekt-Eigenschaften gesetzt (ADR 0020). */
  fieldName?: string;
  path?: string;
  depth?: number;
  defaultOpen?: boolean;
};

/**
 * JSON-Baum ohne Fremdbibliothek: aufklappbar, gefärbt, mit Schutz gegen riesige Antworten
 * (die Mandanten-Liste liefert z. B. 40 Logos in Base64). Jeder Knoten ist markierbar und kennt
 * seinen JSONPath; die Markierung kopiert nur — eingefügt wird in `OperationDetail` (ADR 0020).
 */
export function JsonView({
  value,
  name,
  fieldName,
  path = rootPath,
  depth = 0,
  defaultOpen = true,
  selectedPath,
  onSelect,
}: JsonViewProps) {
  const [open, setOpen] = useState(defaultOpen || depth < 1);

  const selected = selectedPath === path;
  const select = onSelect ? () => onSelect({ path, name: fieldName, value }) : undefined;

  if (value === null) {
    return (
      <Row name={name} selected={selected} onClick={select}>
        <span className="json-null">null</span>
      </Row>
    );
  }

  if (Array.isArray(value)) {
    if (value.length === 0) {
      return (
        <Row name={name} selected={selected} onClick={select}>
          <span className="text-muted">[]</span>
        </Row>
      );
    }

    return (
      <Collapsible
        name={name}
        label={`${value.length} Einträge`}
        open={open}
        onToggle={() => setOpen((v) => !v)}
        onSelect={select}
        selected={selected}
        brackets={["[", "]"]}
      >
        {value.slice(0, 500).map((item, index) => (
          <JsonView
            key={index}
            value={item}
            name={String(index)}
            path={childPath(path, index, true)}
            depth={depth + 1}
            defaultOpen={depth < 1}
            selectedPath={selectedPath}
            onSelect={onSelect}
          />
        ))}
        {value.length > 500 ? <div className="pl-4 text-muted">… {value.length - 500} weitere</div> : null}
      </Collapsible>
    );
  }

  if (typeof value === "object") {
    const entries = Object.entries(value as Record<string, unknown>);
    if (entries.length === 0) {
      return (
        <Row name={name} selected={selected} onClick={select}>
          <span className="text-muted">{"{}"}</span>
        </Row>
      );
    }

    return (
      <Collapsible
        name={name}
        label={`${entries.length} Felder`}
        open={open}
        onToggle={() => setOpen((v) => !v)}
        onSelect={select}
        selected={selected}
        brackets={["{", "}"]}
      >
        {entries.map(([key, child]) => (
          <JsonView
            key={key}
            value={child}
            name={key}
            fieldName={key}
            path={childPath(path, key)}
            depth={depth + 1}
            defaultOpen={depth < 0}
            selectedPath={selectedPath}
            onSelect={onSelect}
          />
        ))}
      </Collapsible>
    );
  }

  if (typeof value === "string") {
    const isLong = value.length > 160;
    return (
      <Row name={name} selected={selected} onClick={select}>
        <span className="json-string">"{isLong ? value.slice(0, 160) : value}"</span>
        {isLong ? <span className="text-muted"> … ({value.length} Zeichen)</span> : null}
      </Row>
    );
  }

  if (typeof value === "number") {
    return (
      <Row name={name} selected={selected} onClick={select}>
        <span className="json-number">{value}</span>
      </Row>
    );
  }

  if (typeof value === "boolean") {
    return (
      <Row name={name} selected={selected} onClick={select}>
        <span className="json-bool">{String(value)}</span>
      </Row>
    );
  }

  return (
    <Row name={name} selected={selected} onClick={select}>
      <span className="text-muted">{String(value)}</span>
    </Row>
  );
}

function Row({
  name,
  children,
  selected,
  onClick,
}: {
  name?: string;
  children: ReactNode;
  selected?: boolean;
  onClick?: () => void;
}) {
  return (
    <div
      onClick={onClick}
      className={`flex min-w-0 gap-1 leading-[1.55] ${onClick ? "cursor-pointer hover:bg-panel2/60" : ""} ${
        selected ? "rounded bg-accent/15 ring-1 ring-accent/40" : ""
      }`}
    >
      {name !== undefined ? <span className="json-key shrink-0">"{name}":</span> : null}
      <span className="min-w-0 break-all">{children}</span>
    </div>
  );
}

function Collapsible({
  name,
  label,
  open,
  onToggle,
  onSelect,
  selected,
  children,
  brackets,
}: {
  name?: string;
  label: string;
  open: boolean;
  onToggle: () => void;
  onSelect?: () => void;
  selected?: boolean;
  children: ReactNode;
  brackets: [string, string];
}) {
  return (
    <div>
      <div className="flex items-center gap-1">
        <button
          type="button"
          onClick={onToggle}
          className="w-3 shrink-0 text-left text-muted hover:text-fg"
          aria-label={open ? "zuklappen" : "aufklappen"}
        >
          {open ? "▾" : "▸"}
        </button>
        <span
          onClick={onSelect}
          className={`flex items-center gap-1 ${onSelect ? "cursor-pointer hover:bg-panel2/60" : ""} ${
            selected ? "rounded bg-accent/15 ring-1 ring-accent/40" : ""
          }`}
        >
          {name !== undefined ? <span className="json-key">"{name}":</span> : null}
          <span className="text-muted">
            {brackets[0]}
            {!open ? ` … ${label} ${brackets[1]}` : ""}
          </span>
        </span>
      </div>
      {open ? (
        <>
          <div className="ml-3 border-l border-line pl-3">{children}</div>
          <div className="ml-0 text-muted">{brackets[1]}</div>
        </>
      ) : null}
    </div>
  );
}

/** Antwort-Body als Baum; Nicht-JSON bleibt Rohtext. Markierung/Kopieren laufen über `ResponseView`. */
export const JsonTree = memo(function JsonTree({
  text,
  selectedPath,
  onSelect,
}: SelectProps & { text: string | null | undefined }) {
  if (text === null || text === undefined || text === "") {
    return <div className="p-3 text-[12px] text-muted">Kein Body.</div>;
  }

  try {
    const parsed = JSON.parse(text) as unknown;
    return (
      <div className="p-3 font-mono text-[11.5px]">
        <JsonView value={parsed} depth={0} selectedPath={selectedPath} onSelect={onSelect} />
      </div>
    );
  } catch {
    return <pre className="overflow-auto p-3 font-mono text-[11.5px] whitespace-pre-wrap">{text}</pre>;
  }
});
