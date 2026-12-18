#!/usr/bin/env node
// Prüft die reine Bedienlogik aus `src/lib/workbench.ts` ohne Test-Framework (ADR 0036–0038).
// Node 24 importiert die TypeScript-Datei direkt (type stripping) — Muster: `values.check.mjs`.
import assert from "node:assert/strict";
import {
  activateTab,
  callSourceChips,
  closeTab,
  defaultFacet,
  emptyTabs,
  facetExists,
  facetsFor,
  filterCalls,
  filterRowsByFacet,
  openTab,
  relativeTimeAt,
  sortOperations,
  typeFilterText,
} from "../src/lib/workbench.ts";

let failures = 0;

function check(name, fn) {
  try {
    fn();
    console.log(`ok   ${name}`);
  } catch (error) {
    failures += 1;
    console.error(`FAIL ${name}`);
    console.error(`     ${error.message}`);
  }
}

function operation(docShort, operationId, path = "/x", method = "GET") {
  return { key: `${docShort}.${operationId}`, doc: `${docShort}-v2`, docShort, operationId, method, path };
}

// --- sortOperations ------------------------------------------------------------------------

check("Sortierung: Doku, dann operationId", () => {
  const sorted = sortOperations([
    operation("veranstaltungen", "GetVeranstaltung"),
    operation("admin", "GetMandantenListe"),
    operation("admin", "CreateMandant"),
    operation("benutzerverwaltung", "GetBenutzerListe"),
  ]);

  assert.deepEqual(
    sorted.map((item) => item.key),
    ["admin.CreateMandant", "admin.GetMandantenListe", "benutzerverwaltung.GetBenutzerListe", "veranstaltungen.GetVeranstaltung"]
  );
});

check("Sortierung: Groß-/Kleinschreibung entscheidet nicht", () => {
  const sorted = sortOperations([operation("admin", "getMandant"), operation("admin", "GetAnlage")]);

  assert.deepEqual(sorted.map((item) => item.operationId), ["GetAnlage", "getMandant"]);
});

check("Sortierung: gleiche operationId über zwei Docs bleibt pro Doku", () => {
  const sorted = sortOperations([
    operation("veranstaltungen", "GetListe"),
    operation("admin", "GetListe"),
    operation("benutzerverwaltung", "GetListe"),
  ]);

  assert.deepEqual(sorted.map((item) => item.docShort), ["admin", "benutzerverwaltung", "veranstaltungen"]);
});

check("Sortierung: Gleichstand über Pfad", () => {
  const sorted = sortOperations([
    operation("admin", "Get", "/b"),
    operation("admin", "Get", "/a"),
  ]);

  assert.deepEqual(sorted.map((item) => item.path), ["/a", "/b"]);
});

check("Sortierung: verändert die Eingabe nicht", () => {
  const input = [operation("b", "X"), operation("a", "Y")];
  sortOperations(input);

  assert.deepEqual(input.map((item) => item.docShort), ["b", "a"]);
});

check("Sortierung: leere Liste", () => {
  assert.deepEqual(sortOperations([]), []);
});

// --- Tabs ----------------------------------------------------------------------------------

check("Tabs: leere Liste, erster Tab wird aktiv", () => {
  const tabs = openTab(emptyTabs, "admin.Get");

  assert.deepEqual(tabs, { keys: ["admin.Get"], active: "admin.Get" });
});

check("Tabs: zweiter Tab angehängt und aktiv", () => {
  const tabs = openTab(openTab(emptyTabs, "a.X"), "b.Y");

  assert.deepEqual(tabs.keys, ["a.X", "b.Y"]);
  assert.equal(tabs.active, "b.Y");
});

check("Tabs: erneutes Öffnen dupliziert nicht, sondern fokussiert", () => {
  const tabs = openTab(openTab(openTab(emptyTabs, "a.X"), "b.Y"), "a.X");

  assert.deepEqual(tabs.keys, ["a.X", "b.Y"]);
  assert.equal(tabs.active, "a.X");
});

check("Tabs: Aktivieren setzt den aktiven Tab, unbekannter Key ändert nichts", () => {
  const tabs = openTab(openTab(emptyTabs, "a.X"), "b.Y");

  assert.equal(activateTab(tabs, "a.X").active, "a.X");
  assert.equal(activateTab(tabs, "fehlt").active, "b.Y");
});

check("Tabs: Schließen eines inaktiven Tabs lässt die Auswahl stehen", () => {
  const tabs = { keys: ["a.X", "b.Y", "c.Z"], active: "b.Y" };
  const next = closeTab(tabs, "a.X");

  assert.deepEqual(next.keys, ["b.Y", "c.Z"]);
  assert.equal(next.active, "b.Y");
});

check("Tabs: Schließen des aktiven Tabs nimmt den rechten Nachbarn", () => {
  const tabs = { keys: ["a.X", "b.Y", "c.Z"], active: "b.Y" };
  const next = closeTab(tabs, "b.Y");

  assert.deepEqual(next.keys, ["a.X", "c.Z"]);
  assert.equal(next.active, "c.Z");
});

check("Tabs: Schließen des letzten aktiven Tabs nimmt den linken Nachbarn", () => {
  const tabs = { keys: ["a.X", "b.Y"], active: "b.Y" };
  const next = closeTab(tabs, "b.Y");

  assert.deepEqual(next.keys, ["a.X"]);
  assert.equal(next.active, "a.X");
});

check("Tabs: letzter Tab geschlossen ergibt keine Auswahl", () => {
  const next = closeTab({ keys: ["a.X"], active: "a.X" }, "a.X");

  assert.deepEqual(next.keys, []);
  assert.equal(next.active, null);
});

check("Tabs: unbekannten Tab schließen ändert nichts", () => {
  const tabs = { keys: ["a.X"], active: "a.X" };

  assert.deepEqual(closeTab(tabs, "b.Y"), tabs);
});

// --- Signal-Facetten -----------------------------------------------------------------------

check("Facetten: WebSockets hat Benachrichtigungen und Rooms", () => {
  assert.deepEqual(facetsFor("websockets").map((facet) => facet.key), ["notifications", "rooms"]);
});

check("Facetten: Push hat Benachrichtigungen und Sends", () => {
  assert.deepEqual(facetsFor("push").map((facet) => facet.key), ["notifications", "sends"]);
});

check("Facetten: Default existiert in beiden Tabs", () => {
  assert.equal(defaultFacet, "notifications");
  assert.equal(facetExists("websockets", defaultFacet), true);
  assert.equal(facetExists("push", defaultFacet), true);
});

check("Facetten: Rooms und Sends sind keine Facetten des jeweils anderen Tabs", () => {
  assert.equal(facetExists("websockets", "sends"), false);
  assert.equal(facetExists("push", "rooms"), false);
});

check("Facetten: Filter liefert nur Zeilen der Facette", () => {
  const rows = [
    { id: "n:1", facet: "notifications" },
    { id: "r:1", facet: "rooms" },
    { id: "n:2", facet: "notifications" },
  ];

  assert.deepEqual(filterRowsByFacet(rows, "notifications").map((row) => row.id), ["n:1", "n:2"]);
  assert.deepEqual(filterRowsByFacet(rows, "rooms").map((row) => row.id), ["r:1"]);
  assert.deepEqual(filterRowsByFacet(rows, "sends"), []);
});

check("Typ-Filter: Felder werden kleingeschrieben verkettet, leere fallen weg", () => {
  assert.equal(typeFilterText(["KeineTokens", null, undefined, "FakePush"]), "keinetokens fakepush");
  assert.equal(typeFilterText(["devkit.test"]), "devkit.test");
  assert.equal(typeFilterText([]), "");
});

// --- filterCalls (ADR 0047) ---------------------------------------------------------------

function call(id, fields = {}) {
  return {
    id,
    system: false,
    url: "/api/benutzer",
    method: "GET",
    operationId: "GetBenutzerListe",
    status: 200,
    ...fields,
  };
}

const callInput = [
  call("manual-1", { url: "/api/admin/mandanten", method: "POST", operationId: "CreateMandant", status: 201 }),
  call("system-1", { system: true, url: "/api/health", operationId: "GetHealth" }),
  call("manual-2", { url: "/api/health-doku", method: "PUT", operationId: "PutHealthDoku", status: 400 }),
  call("system-2", { system: true, url: "/api/health?deep=true", operationId: "GetHealth" }),
];

const ids = (calls) => calls.map((entry) => entry.id);

check("History: Chip-Definition nennt Alle, Manuell, System", () => {
  assert.deepEqual(callSourceChips.map((entry) => entry.key), ["all", "manual", "system"]);
  assert.deepEqual(callSourceChips.map((entry) => entry.label), ["Alle", "Manuell", "System"]);
  assert.ok(callSourceChips.every((entry) => entry.title.length > 0));
});

check("History: Quelle Alle liefert beide Herkünfte, Text leer filtert nicht", () => {
  assert.deepEqual(ids(filterCalls(callInput, "", "all")), ["manual-1", "system-1", "manual-2", "system-2"]);
});

check("History: Manuell schließt System-Calls aus", () => {
  assert.deepEqual(ids(filterCalls(callInput, "", "manual")), ["manual-1", "manual-2"]);
});

check("History: System zeigt nur System-Calls", () => {
  assert.deepEqual(ids(filterCalls(callInput, "", "system")), ["system-1", "system-2"]);
});

check("History: Quelle ohne Einträge ergibt leere Liste", () => {
  const onlyManual = [call("m1"), call("m2")];

  assert.deepEqual(filterCalls(onlyManual, "", "system"), []);
  assert.deepEqual(filterCalls([], "", "all"), []);
});

check("History: Textfilter wirkt innerhalb der Quelle", () => {
  assert.deepEqual(ids(filterCalls(callInput, "health", "system")), ["system-1", "system-2"]);
  assert.deepEqual(ids(filterCalls(callInput, "health", "manual")), ["manual-2"]);
  assert.deepEqual(ids(filterCalls(callInput, "health", "all")), ["system-1", "manual-2", "system-2"]);
});

check("History: Textfilter ist unabhängig von Groß-/Kleinschreibung und trimmt", () => {
  assert.deepEqual(ids(filterCalls(callInput, "  HEALTH  ", "system")), ["system-1", "system-2"]);
  assert.deepEqual(ids(filterCalls(callInput, "createMandant", "manual")), ["manual-1"]);
});

check("History: Textfilter prüft URL, Methode, operationId und Status", () => {
  assert.deepEqual(ids(filterCalls(callInput, "post", "all")), ["manual-1"]);
  assert.deepEqual(ids(filterCalls(callInput, "CreateMandant", "all")), ["manual-1"]);
  assert.deepEqual(ids(filterCalls(callInput, "400", "all")), ["manual-2"]);
  assert.deepEqual(ids(filterCalls(callInput, "/api/admin", "all")), ["manual-1"]);
});

check("History: kein Treffer ergibt leere Liste", () => {
  assert.deepEqual(filterCalls(callInput, "gibtesnicht", "all"), []);
  assert.deepEqual(filterCalls(callInput, "createMandant", "system"), []);
});

check("History: unbekanntes system-Feld gilt als manuell", () => {
  const legacy = call("alt-1", { system: undefined });

  assert.deepEqual(ids(filterCalls([legacy], "", "manual")), ["alt-1"]);
  assert.deepEqual(filterCalls([legacy], "", "system"), []);
});

check("History: Filter verändert die Eingabe nicht", () => {
  const input = [call("a"), call("b", { system: true })];
  filterCalls(input, "api", "system");

  assert.deepEqual(ids(input), ["a", "b"]);
  assert.equal(input[0].system, false);
  assert.equal(input[1].system, true);
});

// --- relativeTimeAt ------------------------------------------------------------------------

const now = Date.parse("2026-11-22T12:00:00Z");

check("Zeit: leer und kaputt bleiben lesbar", () => {
  assert.equal(relativeTimeAt(null, now), "–");
  assert.equal(relativeTimeAt("kein datum", now), "kein datum");
});

check("Zeit: Stufen von gerade bis Tage", () => {
  assert.equal(relativeTimeAt("2026-11-22T11:59:59Z", now), "gerade");
  assert.equal(relativeTimeAt("2026-11-22T11:59:30Z", now), "vor 30s");
  assert.equal(relativeTimeAt("2026-11-22T11:45:00Z", now), "vor 15min");
  assert.equal(relativeTimeAt("2026-11-22T09:00:00Z", now), "vor 3h");
  assert.equal(relativeTimeAt("2026-11-20T12:00:00Z", now), "vor 2d");
});

check("Zeit: läuft mit, wenn nowMs wandert", () => {
  const startedAt = "2026-11-22T11:59:50Z";

  assert.equal(relativeTimeAt(startedAt, now), "vor 10s");
  assert.equal(relativeTimeAt(startedAt, now + 20_000), "vor 30s");
});

// --- Ergebnis ------------------------------------------------------------------------------

if (failures > 0) {
  console.error(`workbench.check: ${failures} Fehler`);
  process.exit(1);
}

console.log("workbench.check: ok");