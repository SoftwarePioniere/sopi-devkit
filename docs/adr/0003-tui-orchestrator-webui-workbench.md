# 0003 — TUI = Orchestrator, WebUI = Workbench

- Status: accepted
- Datum: 2026-12-18
- Betrifft: `sopi-devkit` (`src/DevKit.Cli`, `src/DevKit.Host`, `webui/`)
- Supersedes: —

## Kontext

Anforderung des Menschen (2026-12-18): „Terminal UI für Funktionen" neben der
bestehenden WebUI. Beide surfaces für alle Funktionen anzubieten verdoppelt die
Pflege: Call-Ergebnisse, JSON-Diffs, Timelines und Schemata sind im Browser deutlich
besser darstellbar; Umgebung, Secrets und Tunnel sind Terminal-Dinge. Der Mensch hat
die Rollenverteilung bestätigt (2026-12-18, empfohlene Option).

## Entscheidung

1. **TUI/CLI (`devkit`) ist der Orchestrator:** Config entdecken und validieren,
   Compose (`up|down|nuke`), Setup/Secrets (v0.1), Tunnel (v0.2), Szenarien auslösen
   (Ergebnis: Report-Pfade, Exit-Code, Zeile „Details in der Workbench"), Doctor,
   `devkit open` (WebUI starten/öffnen).
2. **WebUI bleibt die Workbench:** Explorer, Response-Inspektion, History,
   Szenario-Timeline (SSE), Reports, Doku. Sie startet als Host-Prozess aus dem CLI
   (`devkit serve`), nicht als zweites Standbein.
3. Beide surfaces teilen sich `DevKit.Core`; das TUI ist ein Konsument der Engine, kein
   zweites Backend.

## Alternativen

- **TUI gleichwertig inkl. API-Calls** — verworfen: JSON-Bodies und Responses in einem
  Terminal-Grid zu pflegen ist ein zweites UI-Projekt ohne Mehrwert.
- **Kein TUI, nur CLI-Subcommands** — verworfen: für envx-/VM-/Szenario-Auswahl sind
  interaktive Prompts klar schneller; beides geht mit Spectre.Console im selben Kommando.
- **WebUI zurückbauen, alles TUI** — verworfen: Explorer und Timeline sind bereits gebaut
  und das Herzstück.

## Konsequenzen

- **+** Klare Zuständigkeit je surface, keine doppelten Dialoge.
- **+** Szenarien können headless (CI) und interaktiv (TUI/Browser) auf derselben Engine
  laufen.
- **−** Features müssen bewusst einer Rolle zugeordnet werden; „beides halb" ist der
 failure mode, den dieses ADR verhindert.
- **→** TUI-Bibliothek: Spectre.Console (Prompts, Tables, Fortschritt); Terminal.Gui nur,
  falls ein Vollbild-TUI nötig wird — Entscheidung bei Implementierung, kein eigenes ADR.
