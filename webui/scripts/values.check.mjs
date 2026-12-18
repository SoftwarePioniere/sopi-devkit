#!/usr/bin/env node
// Prüft die reine Logik aus `src/lib/values.ts` ohne Test-Framework (ADR 0020, T-0007/T-0008).
// Node 24 importiert die TypeScript-Datei direkt (type stripping) — [T-0007].
import assert from "node:assert/strict";
import {
  childPath,
  clearCopiedJson,
  copyJson,
  getCopiedJson,
  mergeJson,
  mergeTextRecord,
  rootPath,
  subscribeCopiedJson,
  toText,
} from "../src/lib/values.ts";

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

// --- Pfad- und Namensableitung -------------------------------------------------------------

check("Pfad: Wurzel bleibt $", () => {
  assert.equal(rootPath, "$");
});

check("Pfad: Objekt-Eigenschaft", () => {
  assert.equal(childPath(rootPath, "name"), "$.name");
  assert.equal(childPath(rootPath, "funktionsbereich_id"), "$.funktionsbereich_id");
});

check("Pfad: Sonderzeichen als Bracket-Notation", () => {
  assert.equal(childPath(rootPath, "a b"), '$["a b"]');
  assert.equal(childPath(rootPath, 'x"y'), '$["x\\"y"]');
});

check("Pfad: Array-Element", () => {
  assert.equal(childPath(rootPath, 0, true), "$[0]");
  assert.equal(childPath("$.items", 1, true), "$.items[1]");
  assert.equal(childPath("$.items[1]", "titel"), "$.items[1].titel");
});

// --- Kopier-Payload ------------------------------------------------------------------------

const stamp = "2026-11-22T10:00:00.000Z";

check("Payload: Wurzel (ganze Antwort)", () => {
  clearCopiedJson();
  const value = { items: [{ id: "fb-1" }] };
  copyJson({ value, path: rootPath, sourceCallId: "call-1", sourceKey: "query-fb-rollen.GetFunktionsbereiche", copiedAt: stamp });

  const stored = getCopiedJson();
  assert.ok(stored);
  assert.deepEqual(stored.value, value);
  assert.equal(stored.name, undefined);
  assert.equal(stored.path, "$");
  assert.equal(stored.sourceCallId, "call-1");
  assert.equal(stored.sourceKey, "query-fb-rollen.GetFunktionsbereiche");
  assert.equal(stored.copiedAt, stamp);
});

check("Payload: Objekt-Eigenschaft behält den Namen", () => {
  clearCopiedJson();
  copyJson({ value: { id: "x" }, name: "telefone", path: "$.telefone[0]", sourceCallId: "c2", sourceKey: "d.o", copiedAt: stamp });

  const stored = getCopiedJson();
  assert.equal(stored.name, "telefone");
  assert.deepEqual(stored.value, { id: "x" });
});

check("Payload: Listenelement ohne Namen", () => {
  clearCopiedJson();
  copyJson({ value: 42, path: "$.items[1]", sourceCallId: "c3", sourceKey: "d.o", copiedAt: stamp });

  const stored = getCopiedJson();
  assert.equal(stored.name, undefined);
  assert.equal(stored.value, 42);
  assert.equal(stored.path, "$.items[1]");
});

check("Speicher: neue Kopie ersetzt die alte, Abonnenten hören mit", () => {
  clearCopiedJson();
  let notified = 0;
  const unsubscribe = subscribeCopiedJson(() => (notified += 1));

  copyJson({ value: 1, path: "$.a", sourceCallId: "c4", sourceKey: "d.o", copiedAt: stamp });
  copyJson({ value: 2, path: "$.b", sourceCallId: "c5", sourceKey: "d.o", copiedAt: stamp });
  assert.equal(getCopiedJson().value, 2);

  unsubscribe();
  copyJson({ value: 3, path: "$.c", sourceCallId: "c6", sourceKey: "d.o", copiedAt: stamp });
  assert.equal(notified, 2, "nach dem Abmelden kein weiterer Aufruf");
});

// --- Einfügen: mergeJson -------------------------------------------------------------------

check("Merge: Objekt mit Namen wird rekursiv zusammengeführt", () => {
  const target = { data: { titel: "Alt", id: "x" } };
  const result = mergeJson({ titel: "Neu", extra: "neu" }, target, "data");
  assert.deepEqual(result.next, { data: { titel: "Neu", id: "x" } });
  assert.equal(result.count, 1, "nur vorhandene Felder zählen");
});

check("Merge: Objekt ohne Namen füllt gleichnamige Ziele, legt keine an", () => {
  const target = { name: "Alt", telefon: "1" };
  const result = mergeJson({ name: "Neu", unbekannt: "x" }, target);
  assert.deepEqual(result.next, { name: "Neu", telefon: "1" });
  assert.equal(result.count, 1);
});

check("Merge: verschachtelte Objekte rekursiv, Trefferzahl je Blatt", () => {
  const target = { adresse: { ort: "A", plz: "1" }, note: "n" };
  const result = mergeJson({ adresse: { ort: "B" }, note: "m" }, target);
  assert.deepEqual(result.next, { adresse: { ort: "B", plz: "1" }, note: "m" });
  assert.equal(result.count, 2);
});

check("Merge: Array mit Namen ersetzt das Ziel als Ganzes", () => {
  const target = { telefone: [{ nummer: "alt" }] };
  const result = mergeJson([{ nummer: "neu" }], target, "telefone");
  assert.deepEqual(result.next, { telefone: [{ nummer: "neu" }] });
  assert.equal(result.count, 1);
});

check("Merge: Skalar mit Namen ersetzt den Zielwert", () => {
  const result = mergeJson(5, { anzahl: 1 }, "anzahl");
  assert.deepEqual(result.next, { anzahl: 5 });
  assert.equal(result.count, 1);
});

check("Merge: ganze Liste ohne Namen ersetzt nur einen Array-Body", () => {
  const arrayBody = mergeJson([1, 2], [3]);
  assert.deepEqual(arrayBody.next, [1, 2]);
  assert.equal(arrayBody.count, 1);

  const objectBody = mergeJson([1, 2], { a: 1 });
  assert.deepEqual(objectBody.next, { a: 1 });
  assert.equal(objectBody.count, 0);
});

check("Merge: Skalar ohne Namen nur gegen Skalar-Body, nicht gegen Objekt", () => {
  const scalarBody = mergeJson("x", "y");
  assert.equal(scalarBody.next, "x");
  assert.equal(scalarBody.count, 1);

  const objectBody = mergeJson("x", { a: 1 });
  assert.equal(objectBody.count, 0);
});

check("Merge: fehlendes Ziel bleibt unverändert", () => {
  const target = { a: 1 };
  const result = mergeJson({ fehlt: 1 }, target);
  assert.deepEqual(result.next, target);
  assert.equal(result.count, 0);

  const named = mergeJson("x", target, "fehlt");
  assert.deepEqual(named.next, target);
  assert.equal(named.count, 0);
});

check("Merge: null ersetzt als Skalar", () => {
  const result = mergeJson(null, { feld: "x" }, "feld");
  assert.deepEqual(result.next, { feld: null });
  assert.equal(result.count, 1);
});

check("Merge: Zielobjekt bleibt unangetastet (kein Muting)", () => {
  const target = { adresse: { ort: "A" } };
  mergeJson({ adresse: { ort: "B" } }, target);
  assert.equal(target.adresse.ort, "A");
});

// --- Einfügen: mergeTextRecord / toText ----------------------------------------------------

check("Text: nur Skalare, Objekte und Arrays werden übersprungen", () => {
  const record = { id: "", obj: "", arr: "" };
  const result = mergeTextRecord(record, { id: "abc", obj: { a: 1 }, arr: [1] });
  assert.deepEqual(result.next, { id: "abc", obj: "", arr: "" });
  assert.equal(result.count, 1);
});

check("Text: Named Object wird nicht in ein Textfeld geschrieben", () => {
  const result = mergeTextRecord({ id: "alt" }, { a: 1 }, "id");
  assert.equal(result.next.id, "alt");
  assert.equal(result.count, 0);
});

check("Text: Zahl/Boolean/String/null werden korrekt stringifiziert", () => {
  const result = mergeTextRecord({ n: "", b: "", s: "", z: "" }, { n: 42, b: false, s: "x", z: null });
  assert.deepEqual(result.next, { n: "42", b: "false", s: "x", z: "" });
  assert.equal(result.count, 4);
  assert.equal(toText(null), "");
});

check("Text: fehlender Name bleibt unverändert", () => {
  const result = mergeTextRecord({ a: "1" }, "x", "fehlt");
  assert.deepEqual(result.next, { a: "1" });
  assert.equal(result.count, 0);
});

if (failures > 0) {
  console.error(`values.check: ${failures} Fall/Fälle fehlgeschlagen`);
  process.exit(1);
}

console.log("values.check: ok");
