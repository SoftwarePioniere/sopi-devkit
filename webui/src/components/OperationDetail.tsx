import { useEffect, useMemo, useRef, useState, useSyncExternalStore } from "react";
import type { CallRequest, CallResult, Operation } from "../lib/api";
import { useCall, useDoc } from "../lib/hooks";
import { formatDateTime } from "../lib/format";
import { exampleFromSchema, prettyJson, requestBodySchema, schemaFields, tryParseJson, type OpenApiDoc } from "../lib/schema";
import { copiedJsonStore, mergeJson, mergeTextRecord } from "../lib/values";
import { ErrorBox, Field, MethodBadge } from "./atoms";
import { JsonEditor } from "./JsonEditor";
import { ResponseView } from "./ResponseView";

/** Zustand aller vier Bereiche vor einem Einfügen — Grundlage für das einmalige Rückgängig. */
type InsertSnapshot = {
  pathParams: Record<string, string>;
  query: Record<string, string>;
  headers: Record<string, string>;
  bodyText: string;
  bodyTouched: boolean;
};

export function OperationDetail({ operation, active = true }: { operation: Operation; active?: boolean }) {
  const doc = useDoc(operation.docShort);
  const call = useCall();

  const [pathParams, setPathParams] = useState<Record<string, string>>({});
  const [query, setQuery] = useState<Record<string, string>>({});
  const [headers, setHeaders] = useState<Record<string, string>>({});
  const [bodyText, setBodyText] = useState("");
  const [bodyTouched, setBodyTouched] = useState(false);
  const [localError, setLocalError] = useState<string | null>(null);
  const [result, setResult] = useState<CallResult | null>(null);
  const [showSchema, setShowSchema] = useState(false);
  const [insertInfo, setInsertInfo] = useState<string | null>(null);
  const [insertSnapshot, setInsertSnapshot] = useState<InsertSnapshot | null>(null);

  const stored = useSyncExternalStore(copiedJsonStore.subscribe, copiedJsonStore.getSnapshot);

  const bodyRef = useRef<HTMLDivElement | null>(null);

  const openApiDoc = doc.data as OpenApiDoc | undefined;

  const body = useMemo(
    () => requestBodySchema(openApiDoc, operation.path, operation.method),
    [openApiDoc, operation.path, operation.method]
  );

  // Kontextwechsel: Werte für Pfad/Query aus der Operation vorbelegen.
  useEffect(() => {
    const nextPath: Record<string, string> = {};
    const nextQuery: Record<string, string> = {};
    const nextHeaders: Record<string, string> = {};

    for (const parameter of operation.parameters) {
      const initial = parameter.example ?? parameter.enum[0] ?? "";
      if (parameter.in === "path") nextPath[parameter.name] = initial;
      else if (parameter.in === "query") nextQuery[parameter.name] = initial;
      else if (parameter.in === "header") nextHeaders[parameter.name] = "";
    }

    setPathParams(nextPath);
    setQuery(nextQuery);
    setHeaders(nextHeaders);
    setBodyText("");
    setBodyTouched(false);
    setLocalError(null);
    setResult(null);
    setInsertInfo(null);
    setInsertSnapshot(null);
  }, [operation.key]);

  // Sobald das Dokument da ist und die Operation einen Body hat: Beispiel aus dem Schema.
  useEffect(() => {
    if (!openApiDoc || !body.schema || bodyTouched) return;

    const example = exampleFromSchema(openApiDoc, body.schema);
    setBodyText(example === null || example === undefined ? "" : prettyJson(example));
  }, [openApiDoc, body.schema, bodyTouched, operation.key]);

  const fields = useMemo(
    () => (openApiDoc && body.schema ? schemaFields(openApiDoc, body.schema) : []),
    [openApiDoc, body.schema]
  );

  function buildRequest(): CallRequest | null {
    setLocalError(null);

    const missing = operation.parameters
      .filter((p) => p.in === "path" && p.required && !pathParams[p.name]?.trim())
      .map((p) => p.name);

    if (missing.length > 0) {
      setLocalError(`Pfadparameter fehlen: ${missing.join(", ")}`);
      return null;
    }

    let payload: unknown;

    if (bodyText.trim()) {
      const parsed = tryParseJson(bodyText);
      if (!parsed.ok) {
        setLocalError(`Body ist kein gültiges JSON: ${parsed.error}`);
        return null;
      }
      payload = parsed.value;
    }

    const clean = (input: Record<string, string>) =>
      Object.fromEntries(Object.entries(input).filter(([, value]) => value.trim() !== ""));

    return {
      doc: operation.doc,
      operationId: operation.operationId,
      method: operation.method,
      path: operation.path,
      pathParams: clean(pathParams),
      query: clean(query),
      headers: clean(headers),
      body: payload,
    };
  }

  async function execute() {
    const request = buildRequest();
    if (!request) return;

    try {
      const response = await call.mutateAsync(request);
      setResult(response);
    } catch (error) {
      setLocalError(error instanceof Error ? error.message : String(error));
    }
  }

  /**
   * „Werte einfügen" (ADR 0020): der kopierte Knoten ersetzt vorhandene Felder gleichen Namens in
   * Pfad, Query, Header und Body. Atomar — ungültiger Body-Text ändert nichts.
   */
  function insertValues() {
    if (!stored) return;

    setLocalError(null);

    const parsed = bodyText.trim() === "" ? ({ ok: true, value: undefined } as const) : tryParseJson(bodyText);
    if (!parsed.ok) {
      setLocalError(`Body ist kein gültiges JSON: ${parsed.error}`);
      return;
    }

    const nextBody = mergeJson(stored.value, parsed.value, stored.name);
    const nextPath = mergeTextRecord(pathParams, stored.value, stored.name);
    const nextQuery = mergeTextRecord(query, stored.value, stored.name);
    const nextHeaders = mergeTextRecord(headers, stored.value, stored.name);
    const count = nextBody.count + nextPath.count + nextQuery.count + nextHeaders.count;

    if (count === 0) {
      setInsertInfo("keine passenden Felder");
      setInsertSnapshot(null);
      return;
    }

    setInsertSnapshot({ pathParams, query, headers, bodyText, bodyTouched });
    setPathParams(nextPath.next);
    setQuery(nextQuery.next);
    setHeaders(nextHeaders.next);

    if (nextBody.count > 0) {
      setBodyText(prettyJson(nextBody.next));
      // Sonst überschreibt der Schema-Effekt die eingefügten Werte.
      setBodyTouched(true);
    }

    setInsertInfo(`${count} Feld${count === 1 ? "" : "er"} ersetzt`);
  }

  /** Einmaliges Rückgängig: stellt den exakten Zustand aller vier Bereiche wieder her. */
  function undoInsert() {
    if (!insertSnapshot) return;

    setPathParams(insertSnapshot.pathParams);
    setQuery(insertSnapshot.query);
    setHeaders(insertSnapshot.headers);
    setBodyText(insertSnapshot.bodyText);
    setBodyTouched(insertSnapshot.bodyTouched);
    setInsertSnapshot(null);
    setInsertInfo("rückgängig gemacht");
  }

  useEffect(() => {
    // Nur der sichtbare Tab reagiert auf ⌘↵ — sonst würden alle offenen Tabs gleichzeitig ausführen.
    if (!active) return;

    function onKey(event: KeyboardEvent) {
      if ((event.metaKey || event.ctrlKey) && event.key === "Enter") {
        event.preventDefault();
        void execute();
      }
    }

    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  });

  const pathParamsList = operation.parameters.filter((p) => p.in === "path");
  const queryList = operation.parameters.filter((p) => p.in === "query");
  const headerList = operation.parameters.filter((p) => p.in === "header");

  return (
    <div className="flex h-full min-h-0 flex-col">
      <div className="border-b border-line px-4 py-3">
        <div className="flex flex-wrap items-center gap-2">
          <MethodBadge method={operation.method} />
          <span className="font-mono text-[12.5px] break-all">{operation.path}</span>
          <button
            type="button"
            className="btn ml-auto"
            onClick={() => setShowSchema((value) => !value)}
            disabled={!body.schema}
            title={body.schema ? "Body-Schema anzeigen" : "Diese Operation hat keinen JSON-Body"}
          >
            Schema
          </button>
        </div>
        <div className="mt-1.5 flex flex-wrap items-center gap-2 text-[11px] text-muted">
          <span className="chip" title="Dokument + operationId — operationIds sind nur pro Dokument eindeutig">
            {operation.docShort}.{operation.operationId}
          </span>
          {operation.tags.map((tag) => (
            <span key={tag} className="chip">
              {tag}
            </span>
          ))}
          {!operation.requiresAuth ? <span className="chip">ohne Auth</span> : null}
        </div>
        {operation.summary ? <div className="mt-2 text-[12.5px] text-fg/90">{operation.summary}</div> : null}
        {stored ? (
          <div className="mt-1.5 flex flex-wrap items-center gap-1.5 text-[10.5px] text-muted">
            <span>Werte-Speicher:</span>
            <span className="font-mono text-fg/80" title={stored.path}>
              {stored.path}
            </span>
            <span>aus {stored.sourceKey}</span>
            <span>· {formatDateTime(stored.copiedAt)}</span>
          </div>
        ) : null}
      </div>

      <div className="min-h-0 flex-1 overflow-auto">
        <div className="flex flex-col gap-4 px-4 py-3">
          {operation.parameters.length === 0 && !operation.hasBody ? (
            <div className="text-[12px] text-muted">Keine Parameter, kein Body — direkt ausführbar.</div>
          ) : null}

          {pathParamsList.length > 0 ? (
            <section className="grid grid-cols-1 gap-3 md:grid-cols-2">
              {pathParamsList.map((parameter) => (
                <Field
                  key={parameter.name}
                  label={
                    <>
                      {parameter.name} <span className="text-muted/70">(Pfad)</span>
                    </>
                  }
                  hint={parameter.description}
                >
                  <input
                    className="input font-mono"
                    value={pathParams[parameter.name] ?? ""}
                    placeholder={parameter.example ?? parameter.type ?? ""}
                    onChange={(event) => setPathParams((prev) => ({ ...prev, [parameter.name]: event.target.value }))}
                  />
                </Field>
              ))}
            </section>
          ) : null}

          {queryList.length > 0 ? (
            <section className="flex flex-col gap-3">
              <div className="text-[11px] font-medium tracking-wide text-muted uppercase">Query</div>
              <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
                {queryList.map((parameter) => (
                  <Field
                    key={parameter.name}
                    label={
                      <>
                        {parameter.name}
                        {parameter.required ? <span className="ml-1 text-err">*</span> : null}
                      </>
                    }
                    hint={parameter.description}
                  >
                    {parameter.enum.length > 0 ? (
                      <select
                        className="input"
                        value={query[parameter.name] ?? ""}
                        onChange={(event) => setQuery((prev) => ({ ...prev, [parameter.name]: event.target.value }))}
                      >
                        <option value="">—</option>
                        {parameter.enum.map((value) => (
                          <option key={value} value={value}>
                            {value}
                          </option>
                        ))}
                      </select>
                    ) : (
                      <input
                        className="input font-mono"
                        value={query[parameter.name] ?? ""}
                        placeholder={parameter.type ?? ""}
                        onChange={(event) => setQuery((prev) => ({ ...prev, [parameter.name]: event.target.value }))}
                      />
                    )}
                  </Field>
                ))}
              </div>
            </section>
          ) : null}

          {headerList.length > 0 ? (
            <section className="flex flex-col gap-3">
              <div className="text-[11px] font-medium tracking-wide text-muted uppercase">Header</div>
              <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
                {headerList.map((parameter) => (
                  <Field key={parameter.name} label={parameter.name} hint={parameter.description}>
                    <input
                      className="input font-mono"
                      value={headers[parameter.name] ?? ""}
                      placeholder={parameter.example ?? ""}
                      onChange={(event) => setHeaders((prev) => ({ ...prev, [parameter.name]: event.target.value }))}
                    />
                  </Field>
                ))}
              </div>
            </section>
          ) : null}

          {operation.hasBody ? (
            <section className="flex flex-col gap-2" ref={bodyRef}>
              <div className="flex items-center gap-2">
                <span className="text-[11px] font-medium tracking-wide text-muted uppercase">Body</span>
                <span className="chip">{body.contentType ?? "application/json"}</span>
                {body.schema ? <span className="text-[11px] text-muted">aus dem Schema vorbelegt</span> : null}
                <button
                  type="button"
                  className="btn ml-auto"
                  onClick={() => {
                    if (!openApiDoc || !body.schema) return;
                    setBodyText(prettyJson(exampleFromSchema(openApiDoc, body.schema)));
                    setBodyTouched(false);
                  }}
                >
                  Beispiel neu erzeugen
                </button>
              </div>
              <JsonEditor
                value={bodyText}
                rows={Math.min(24, Math.max(8, bodyText.split("\n").length))}
                onChange={(next) => {
                  setBodyText(next);
                  setBodyTouched(true);
                }}
              />
            </section>
          ) : null}

          <div className="flex flex-wrap items-center gap-2">
            <button type="button" className="btn btn-primary" onClick={execute} disabled={call.isPending}>
              {call.isPending ? "läuft …" : "Ausführen"}
              <span className="ml-1 text-[10px] opacity-70">⌘↵</span>
            </button>
            <button
              type="button"
              className="btn"
              onClick={insertValues}
              disabled={!stored}
              title={
                stored
                  ? `Kopierten Knoten ${stored.path} aus ${stored.sourceKey} einfügen`
                  : "Werte-Speicher ist leer — im Antwort-Baum einen Knoten markieren und kopieren"
              }
            >
              Werte einfügen
            </button>
            {insertSnapshot ? (
              <button type="button" className="btn" onClick={undoInsert} title="Stellt alle vier Bereiche wieder her">
                Rückgängig
              </button>
            ) : null}
            <button
              type="button"
              className="btn"
              disabled
              title="Verfügbar in Phase 2 (Szenario-Engine)"
            >
              Als Szenario-Schritt
            </button>
            <span className="text-[11px] text-muted">
              Token und <code>MandantId</code> setzt der Host aus der Kontext-Leiste.
            </span>
            {insertInfo ? <span className="text-[11px] text-accent">{insertInfo}</span> : null}
          </div>

          {localError ? <ErrorBox title="Anfrage nicht abgeschickt" detail={localError} /> : null}
          {call.error ? <ErrorBox title="Call fehlgeschlagen" detail={call.error.message} /> : null}

          {showSchema && fields.length > 0 ? (
            <section className="rounded-md border border-line">
              <div className="flex items-center gap-2 border-b border-line px-3 py-2 text-[11px] tracking-wide text-muted uppercase">
                Body-Schema
                <button type="button" className="btn ml-auto" onClick={() => setShowSchema(false)}>
                  schließen
                </button>
              </div>
              <div className="max-h-64 overflow-auto p-3 font-mono text-[11px]">
                {fields.map((field, index) => (
                  <div key={`${field.name}-${index}`} className="flex gap-2 leading-[1.6]" style={{ paddingLeft: field.depth * 14 }}>
                    <span className={field.required ? "text-fg" : "text-muted"}>
                      {field.name}
                      {field.required ? <span className="text-err">*</span> : null}
                    </span>
                    <span className="text-accent">{field.type}</span>
                    {field.enumValues ? <span className="text-muted">[{field.enumValues.join(", ")}]</span> : null}
                    {field.description ? (
                      <span className="truncate text-muted/80" title={field.description}>
                        {field.description}
                      </span>
                    ) : null}
                  </div>
                ))}
              </div>
            </section>
          ) : null}
        </div>
      </div>

      {result ? (
        <div className="flex h-[42%] min-h-[220px] flex-col border-t border-line bg-panel">
          <ResponseView call={result} onReplay={execute} />
        </div>
      ) : null}
    </div>
  );
}
