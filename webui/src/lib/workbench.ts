/**
 * Reine Bedienlogik der Workbench (ADR 0036–0038): Sortierung der Operationsliste, offene Call-Tabs,
 * Signal-Facetten und relative Zeitangaben. Kein React, kein DOM — geprüft von
 * `ui/scripts/workbench.check.mjs`.
 */
import type { CallResult, CallSource, Operation } from "./api";

/** Sprachneutraler Textvergleich: Kleinschreibung, dann Zeichenvergleich (kein Locale). */
function compareText(left: string, right: string): number {
  const a = left.toLowerCase();
  const b = right.toLowerCase();

  if (a === b) return 0;
  return a < b ? -1 : 1;
}

/** Sortiert nach Dokument, dann `operationId`; Gleichstand über Pfad und Verb (ADR 0036 Punkt 5). */
export function sortOperations(operations: readonly Operation[]): Operation[] {
  return [...operations].sort(
    (left, right) =>
      compareText(left.docShort, right.docShort) ||
      compareText(left.operationId, right.operationId) ||
      compareText(left.path, right.path) ||
      compareText(left.method, right.method)
  );
}

// --- Offene Tabs ---------------------------------------------------------------------------

/** Offene Operationen in Reihenfolge; `active` ist der `operation.key` des sichtbaren Tabs. */
export type OpenTabs = {
  keys: string[];
  active: string | null;
};

export const emptyTabs: OpenTabs = { keys: [], active: null };

/** Öffnet eine Operation; ein bereits offener Tab wird nur fokussiert (ADR 0036 Punkt 1). */
export function openTab(tabs: OpenTabs, key: string): OpenTabs {
  if (tabs.keys.includes(key)) return tabs.active === key ? tabs : { ...tabs, active: key };
  return { keys: [...tabs.keys, key], active: key };
}

export function activateTab(tabs: OpenTabs, key: string): OpenTabs {
  if (!tabs.keys.includes(key) || tabs.active === key) return tabs;
  return { ...tabs, active: key };
}

/** Schließt den Tab; der rechte, sonst der linke Nachbar wird aktiv (ADR 0036 Punkt 1). */
export function closeTab(tabs: OpenTabs, key: string): OpenTabs {
  const index = tabs.keys.indexOf(key);
  if (index < 0) return tabs;

  const keys = tabs.keys.filter((value) => value !== key);
  if (tabs.active !== key) return { keys, active: tabs.active };

  return { keys, active: keys[index] ?? keys[index - 1] ?? null };
}

// --- Signal-Facetten -----------------------------------------------------------------------

export type SignalKind = "websockets" | "push";
export type SignalFacet = "notifications" | "rooms" | "sends";

export type FacetDefinition = {
  key: SignalFacet;
  label: string;
};

const websocketFacets: FacetDefinition[] = [
  { key: "notifications", label: "Benachrichtigungen" },
  { key: "rooms", label: "Rooms" },
];

const pushFacets: FacetDefinition[] = [
  { key: "notifications", label: "Benachrichtigungen" },
  { key: "sends", label: "Sender & App-Filter" },
];

/** Facetten je Haupt-Tab (ADR 0038 Punkt 2); die Haupt-Tabs selbst bleiben getrennt. */
export function facetsFor(kind: SignalKind): FacetDefinition[] {
  return kind === "websockets" ? websocketFacets : pushFacets;
}

export const defaultFacet: SignalFacet = "notifications";

export function facetExists(kind: SignalKind, facet: SignalFacet): boolean {
  return facetsFor(kind).some((entry) => entry.key === facet);
}

/** Nur Zeilen der aktiven Facette; die Abschnitte der alten Mischliste entfallen (ADR 0038 Punkt 3). */
export function filterRowsByFacet<T extends { facet: SignalFacet }>(rows: readonly T[], facet: SignalFacet): T[] {
  return rows.filter((row) => row.facet === facet);
}

/**
 * Typ-Filter-Text einer Zeile: normalisiert auf Kleinschreibung und hängt mehrere Felder aneinander.
 * Benachrichtigungen liefern `notificationType`, Rooms `on`, Sends Typ/Status/Sender (ADR 0038).
 */
export function typeFilterText(values: ReadonlyArray<string | null | undefined>): string {
  return values
    .filter((value): value is string => Boolean(value))
    .join(" ")
    .toLowerCase();
}

// --- History (ADR 0047) --------------------------------------------------------------------

export type CallSourceChip = {
  key: CallSource;
  label: string;
  /** Erklärt „Manuell“: alle Nicht-System-Calls inklusive Szenario-Läufen (ADR 0047 Punkt 5). */
  title: string;
};

export const callSourceChips: CallSourceChip[] = [
  { key: "all", label: "Alle", title: "Alle Calls: manuelle, Szenario- und System-Calls" },
  { key: "manual", label: "Manuell", title: "Alle Nicht-System-Calls — manuell im Explorer und Szenario-Läufe" },
  { key: "system", label: "System", title: "Vom Devkit ausgelöste Diagnose-Calls (Health)" },
];

/**
 * Quellen- und Textfilter der History zusammen (ADR 0047 Punkt 4). Reine Funktion ohne DOM:
 * `manual` schließt System-Calls aus, `system` die übrigen, `all` lässt beide zu; danach gilt der
 * bisherige Textvergleich über `url`, `method`, `operationId`, `status`. Die Eingabe bleibt unberührt.
 */
export function filterCalls(calls: readonly CallResult[], text: string, source: CallSource): CallResult[] {
  const needle = text.trim().toLowerCase();

  return calls.filter((call) => {
    const system = call.system === true;
    if (source === "manual" && system) return false;
    if (source === "system" && !system) return false;
    if (!needle) return true;

    return (
      call.url.toLowerCase().includes(needle) ||
      call.method.toLowerCase().includes(needle) ||
      (call.operationId ?? "").toLowerCase().includes(needle) ||
      String(call.status).includes(needle)
    );
  });
}

// --- Zeitangaben ---------------------------------------------------------------------------

/** Wie `format.relativeTime`, aber mit vorgegebenem „jetzt" — damit die Anzeige mitläuft (ADR 0037). */
export function relativeTimeAt(iso: string | undefined | null, nowMs: number): string {
  if (!iso) return "–";

  const then = new Date(iso).getTime();
  if (Number.isNaN(then)) return iso;

  const seconds = Math.round((nowMs - then) / 1000);

  if (seconds < 5) return "gerade";
  if (seconds < 60) return `vor ${seconds}s`;
  if (seconds < 3600) return `vor ${Math.round(seconds / 60)}min`;
  if (seconds < 86400) return `vor ${Math.round(seconds / 3600)}h`;
  return `vor ${Math.round(seconds / 86400)}d`;
}