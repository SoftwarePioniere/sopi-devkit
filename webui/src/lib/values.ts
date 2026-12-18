/**
 * Zwischenspeicher für beliebiges JSON aus einer Antwort (ADR 0020).
 *
 * Bewusst ohne React und ohne Host: die Datei läuft auch direkt unter Node im Prüfskript
 * (`ui/scripts/values.check.mjs`). Der Speicher ist flüchtig — ein Reload der Seite leert ihn.
 */

export type CopiedJson = {
  /** Der markierte Knoten, unverändert mit seinem JSON-Typ. */
  value: unknown;
  /** Feldname, wenn der Knoten eine Objekt-Eigenschaft ist; sonst `undefined`. */
  name?: string;
  /** JSONPath für die Anzeige, z. B. `$.items[1].name`. */
  path: string;
  /** Id des Calls, aus dem kopiert wurde. */
  sourceCallId: string;
  /** `doc.op` der Quelle. */
  sourceKey: string;
  /** Zeitpunkt der Kopie (ISO 8601). */
  copiedAt: string;
};

const SIMPLE_KEY = /^[A-Za-z_][A-Za-z0-9_]*$/;

/**
 * Pfad eines Kindknotens: Objekt-Eigenschaften als `.name` (bzw. `["…"]` bei Sonderzeichen),
 * Array-Elemente als `[index]`.
 */
export function childPath(path: string, key: string | number, isIndex = false): string {
  if (isIndex) return `${path}[${key}]`;
  if (typeof key === "number") return `${path}[${key}]`;

  return SIMPLE_KEY.test(key) ? `${path}.${key}` : `${path}[${JSON.stringify(key)}]`;
}

/** JSONPath-Wurzel eines Antwort-Bodys. */
export const rootPath = "$";

// --- Einfügen in den Request (ADR 0020) ----------------------------------------------------

export type MergeResult<T = unknown> = { next: T; count: number };

export function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function isScalar(value: unknown): boolean {
  return value === null || typeof value === "string" || typeof value === "number" || typeof value === "boolean";
}

function has(target: Record<string, unknown>, key: string): boolean {
  return Object.prototype.hasOwnProperty.call(target, key);
}

/** Objekt rekursiv zusammenführen: nur vorhandene Ziele, jede ersetzte Stelle zählt einmal. */
function mergeObject(source: Record<string, unknown>, target: Record<string, unknown>): MergeResult<Record<string, unknown>> {
  let count = 0;
  const next: Record<string, unknown> = { ...target };

  for (const [key, value] of Object.entries(source)) {
    if (!has(target, key)) continue;

    const existing = target[key];
    if (isPlainObject(value) && isPlainObject(existing)) {
      const inner = mergeObject(value, existing);
      next[key] = inner.next;
      count += inner.count;
    } else {
      next[key] = value;
      count += 1;
    }
  }

  return { next, count };
}

/**
 * Fügt einen kopierten JSON-Knoten in ein Ziel ein (ADR 0020). Es entstehen **keine neuen
 * Felder**; gematcht wird nach exaktem Feldnamen (case-sensitive).
 *
 * - `name` gesetzt: nur die gleichnamige Eigenschaft des Ziel-Objekts wird betrachtet; sind
 *   Quelle und Ziel beide Objekte, wird rekursiv zusammengeführt, sonst der Zielwert als Ganzes
 *   ersetzt (Array, Skalar).
 * - ohne `name`: Objekt-Quellen mischen ihre Eigenschaften rekursiv; Array/Skalar ersetzen das
 *   Ziel nur, wenn dessen Typ passt.
 */
export function mergeJson(source: unknown, target: unknown, name?: string): MergeResult {
  if (name !== undefined) {
    if (!isPlainObject(target) || !has(target, name)) return { next: target, count: 0 };

    const existing = target[name];
    if (isPlainObject(source) && isPlainObject(existing)) {
      const inner = mergeObject(source, existing);
      return { next: { ...target, [name]: inner.next }, count: inner.count };
    }

    return { next: { ...target, [name]: source }, count: 1 };
  }

  if (isPlainObject(source) && isPlainObject(target)) return mergeObject(source, target);
  if (Array.isArray(source) && Array.isArray(target)) return { next: source, count: 1 };
  if (isScalar(source) && isScalar(target)) return { next: source, count: 1 };

  return { next: target, count: 0 };
}

/** Textdarstellung für Pfad, Query und Header: `string` unverändert, `null` leer. */
export function toText(value: unknown): string {
  if (value === null || value === undefined) return "";
  if (typeof value === "string") return value;

  return String(value);
}

/**
 * Textfelder (Pfad/Query/Header) übernehmen nur Skalare; Objekte und Arrays werden übersprungen
 * (ADR 0020). Ohne `name` verteilen sich die Objektfelder der Quelle auf gleichnamige Felder.
 */
export function mergeTextRecord(
  record: Record<string, string>,
  source: unknown,
  name?: string
): MergeResult<Record<string, string>> {
  if (name !== undefined) {
    if (!has(record, name) || !isScalar(source)) return { next: record, count: 0 };

    return { next: { ...record, [name]: toText(source) }, count: 1 };
  }

  if (!isPlainObject(source)) return { next: record, count: 0 };

  let count = 0;
  const next = { ...record };

  for (const [key, value] of Object.entries(source)) {
    if (!has(record, key) || !isScalar(value)) continue;

    next[key] = toText(value);
    count += 1;
  }

  return { next, count };
}

let current: CopiedJson | null = null;
const listeners = new Set<() => void>();

function emit() {
  for (const listener of listeners) listener();
}

/** Legt einen neuen Knoten in den Speicher; eine ältere Kopie wird ersetzt. */
export function copyJson(entry: CopiedJson): CopiedJson {
  current = entry;
  emit();
  return entry;
}

export function clearCopiedJson(): void {
  if (current === null) return;
  current = null;
  emit();
}

export function getCopiedJson(): CopiedJson | null {
  return current;
}

export function subscribeCopiedJson(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/**
 * Adapter für `useSyncExternalStore`: solange ein Snapshot-Objekt unverändert bleibt, rendert
 * React nicht neu — deshalb geben wir den Eintrag selbst zurück, nicht eine Kopie.
 */
export const copiedJsonStore = {
  subscribe: subscribeCopiedJson,
  getSnapshot: getCopiedJson,
};
