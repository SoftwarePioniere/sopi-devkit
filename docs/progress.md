# Progress — sopi-devkit

Chronik mit Datum und Verifikation. Kein Status-Update ohne Datum.

## 2026-12-18 — Konstitution: Plan und Grundsatz-ADRs

- Repo `sopi-devkit` gegründet (leer, `main` ohne Commits zu diesem Zeitpunkt);
  Diskussion mit dem Menschen über Generisch-Machen von `orga-app-devkit`.
- Entschieden (Mensch, je empfohlene Option): .NET self-contained Single-File als
  `devkit` · TUI = Orchestrator / WebUI = Workbench · Update-Check + `devkit update` ·
  v0 = Fork + Entorganisieren, neue Features danach.
- Angelegt: `docs/plan/devkit-plan.md`, `docs/adr/0000–0005` + Index,
  `docs/tickets/_template.md`, `docs/features.md`, dieses Progress, `AGENTS.md`.
- Verifikation: `ls docs/plan docs/adr docs/tickets` zeigt die Artefakte; ADR-Status
  `accepted` entspricht den vier Entscheidungsrunden dieses Datums.

Offen (nächste Schritte, Reihenfolge aus ADR 0005):

0. Nachtrag am selben Tag (Mensch): Kontext-Slots brauchen einen eigenen
   Ausführungs-User — `admin.GetMandantenListe` läuft als `SystemAdmin`
   (`MandantenService.cs:42`), Fallback `GetMeineMandanten` als aktueller User.
   Schema accordingly um `as` und `fallback` ergänzt (Plan §4, ADR 0002 Punkt 4).

1. v0-Tickets blättern (Config/Schema → AuthProvider/Kontext → Host/SPA → CLI/Compose →
   Release-Kanal → orga-Migration).
2. `.opencode/`-Agenten (feature-coach, implementer) und `/feature`-/`/implement`-
   Commands als Vorlage übernehmen.
3. Release-Repo-Setup: GitHub Actions Workflow, `SoftwarePioniere`-Org prüfen.
4. Offene Punkte aus der Diskussion, noch ohne ADR: Default-Port-Überschreibungsregel,
   Trimm-Entscheidung (0001 →), Verhalten mehrerer Config-Repos auf einer Maschine
   (Host-Port je Projekt).
