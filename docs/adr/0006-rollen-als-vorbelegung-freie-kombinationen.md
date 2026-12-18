# 0006 — Rollen als Vorbelegung, freie Feature-Kombinationen im TUI

- Status: accepted
- Datum: 2026-12-18
- Betrifft: `sopi-devkit` (`src/DevKit.Cli`, Schema), Config-Repos
- Supersedes: — (präzisiert [0003](0003-tui-orchestrator-webui-workbench.md) zu „Features einer
  Rolle zuordnen", ersetzt es nicht)

## Kontext

Anforderung des Menschen (2026-12-18): „features werden einer rolle als eine art
vorbelegung zugeordnet. der benutzer soll auch vollständig eigene feature kombinationen
starten können." Im Vorgänger gab es dafür zwei starige „Entwicklersichten A/B"
(orga-ADR 0034) — mehr als zwei Varianten waren dort nicht abbildbar. ADR 0003 sagt,
dass Features bewusst einer Oberfläche (TUI/WebUI) zugeordnet werden; das bleibt die
Pflege-Regel. Dieser ADR regelt den anderen Punkt: **Was startet man wie** im TUI.

## Entscheidung

1. Config-Repos definieren **Rollen** (`roles:` in devkit.yaml): benannte Vorbelegungen
   aus Compose-Commands, optionalem Szenario-Lauf und optionalem Öffnen der Workbench —
   genau die Kombinationen, die ein Projekt für typische Anforderungen vorsieht.
2. Das TUI bietet beides gleichwertig:
   - **Rolle starten** (Auswahl aus `roles:`, preset) und
   - **Freie Kombination** (Mehrfachauswahl aller `compose.commands`, optional Szenario,
     optional Workbench öffnen) — jede startbare Einzelaktion ist auch kombinierbar.
3. Ausführung ist für beide Wege dieselbe Maschine: needs-graph der Compose-Commands
   (Topo-Sortierung, Zyklen = Config-Fehler), dann sequenziell `up`, dann Szenario über
   den laufenden Host, dann Statusausgabe. `--dry-run` zeigt den Plan.
4. Headless-Parallele: `devkit up <command>...` akzeptiert mehrere Compose-Commands;
   `devkit start <role>` nutzt eine Rolle. Presets sind Convenience, keine Kapselung —
   Rollen können keine Compose-Commands referenzieren, die es nicht auch einzeln gäbe.

## Alternativen

- **Nur Rollen (statische Views wie Vorgänger A/B)** — verworfen: genau die Starrheit,
  die der Mensch beendet haben will.
- **Nur freie Kombination ohne Rollen** — verworfen: die typischen 2–3 Fälle per
  Mehrfachauswahl durchzuklicken ist täglich Reibung; Presets sind der Mehrwert.
- **Rollen als Code im Tool** — verworfen: widerspricht ADR 0002 (projektblind).

## Konsequenzen

- **+** Neue Anforderung = neue Rolle im Config-Repo, kein Tool-Release.
- **+** TUI-Menü bleibt klein: Rollen oben, „Frei kombinieren…" darunter.
- **−** Schema wächst um `roles:` (Liste von Namensäufen auf `compose.commands` +
  `scenarios`) — `config validate` prüft die Referenzen.
- **−** Kombinierte Läufe brauchen saubere Fehler-Behandlung (ein Command scheitert
  mitten in der Kette: Plan, Status, Abbruchgrund ausgeben; kein halber Stack ohne Hinweis).
- **→** Umsetzung in CLI (`ComposeRunner` mit needs-Graph, `start`/`up`-Kommandos,
  TUI-Auswahl) und Schema — Teil von v0, nicht v0.1.
