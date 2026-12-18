# AGENTS.md — sopi-devkit

## Was ist das

Generisches Entwickler-Werkzeug (Kommando `devkit`): Workbench für API-Calls aus
OpenAPI-Dokumenten, Szenario-Engine, Compose-Orchestrierung, TUI-Orchestrator.
**Kein Projektwissen im Tool** — Projekte bringen `devkit.yaml` plus Szenarien und
Compose-Dateien in eigenen Config-Repos mit (ADR 0002).

Referenzprojekte (Geschwisterverzeichnisse):

- `../orga-app-devkit` — Vorgänger, wird erstes Config-Repo (ADR 0005); Quelle für
  Verhalten, ADRs und Runbooks
- `../orga-app-tools` — PowerShell-Vorbilder für setup/envx (`setup-env.ps1`) und
  ssh-Tunnel (`ssh-connect.ps1`)
- `../orga-app-api`, `../orga-app-clients` — Produktrepo des Referenzprojekts orga-app

Grundlagen: [`docs/plan/devkit-plan.md`](docs/plan/devkit-plan.md) ·
[`docs/adr/`](docs/adr/) · Stand: [`docs/features.md`](docs/features.md),
[`docs/progress.md`](docs/progress.md).

## Pflichtregeln

1. **Doku vor Code.** Entscheidung zuerst als ADR (`docs/adr/`, Status `proposed` →
   `accepted` bei Umsetzung), dann Ticket in `docs/tickets/`, dann Code.
   Vorlage: `docs/adr/0000-template.md`.
2. **ADRs werden nie umgeschrieben**, nur `superseded by NNNN`; Index mitpflegen.
3. **`docs/progress.md` bei jeder Phasengrenze fortschreiben** — Datum, Erledigtes,
   Offenes, Verifikation (ausgeführte Befehle + Ergebnis).
4. **Abweichung vom Plan** = neues ADR + Verweis im Plan.
5. **Wiederkehrende Handgriffe** gehören in `docs/runbooks/`, nicht in den Chatverlauf.

## Feature-Workflow (Agenten)

Wie im Vorgänger (orga-ADR 0015/0019): zwei getrennte Agenten — **`feature-coach`**
diskutiert und schreibt nur `docs/` (ADR `proposed`, Tickets, `features.md`, Progress),
der **Mensch** prüft und übergibt, der **`implementer`** setzt genau ein Ticket um,
verifiziert, lässt Änderungen uncommittet (Commit nur auf ausdrückliche Aufforderung,
kein Push). Die Agenten-Definitionen (`.opencode/`, `/feature`, `/implement`) werden als
Vorlage übernommen, sobald Code existiert — bis dahin manuell nach diesem Schema.

## Technische Leitplanken

- **Core ist projektblind** (ADR 0002): passt etwas nicht ins Schema, ist es ein
  Feature-Request am Tool oder Extension-Punkt — nie harter Projektname/-pfad/-Port
  in `src/`. Neue Schema-Sections nur gegen ein real nutzendes Config-Repo.
- **Rollen:** TUI/CLI = Orchestrator, WebUI = Workbench (ADR 0003); beide auf
  demselben `DevKit.Core`.
- **Szenario-Schritte nennen `doc` + `op`** aus den OpenAPI-Dokumenten (orga-ADR 0005);
  mutierende Schritte brauchen `verify`.
- **Kein Reset-Endpoint** (orga-ADR 0004); `nuke` fasst nur das Compose-Projekt aus
  `devkit.yaml` an und lässt gestoppt (orga-ADR 0045) — beides wird bei Übernahme ein
  eigenes sopi-ADR.
- **Keine Secrets dort, wo sie nicht hingehören:** keine Klartext-Tokens in Exports,
  Logs oder Reports (orga-Muster `.http`-Maske); `devkit update` prüft SHA-256 (ADR 0004).
- **Updates nur auf Zuruf** (ADR 0004); Netzwerkzugriff des Tools beschränkt auf
  Release-API und die in `devkit.yaml` genannten Endpunkte.

## Konventionen

- 4 Spaces, UTF-8, max. 140 Zeichen (`.editorconfig`).
- C#: `Nullable enable`, `LangVersion latest`, central package management
  (`Directory.Packages.props`).
- Tests: TUnit auf Microsoft.Testing.Platform (`dotnet test`).
- JSON/YAML: 2 Spaces; `devkit.yaml` gegen `schema/devkit.schema.json`.

## Stand der Befehle

Noch kein Code. Geplant (Plan §3/§5): `devkit config validate` · `devkit up|down|nuke` ·
`devkit serve|open|doctor` · `devkit scenarios` · `devkit update` · v0.1 `devkit
setup|secrets pull` · v0.2 `devkit tunnel`. Bis v0 existiert: `../orga-app-devkit/scripts/dev.sh`.
