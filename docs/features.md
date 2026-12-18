# Features — sopi-devkit

Zentrales Register: was ist umgesetzt, in Arbeit, geplant. Quellen:
[`plan/devkit-plan.md`](plan/devkit-plan.md) · [`adr/`](adr/) · [`progress.md`](progress.md) ·
[`tickets/`](tickets/).

| Status | Bedeutung |
|---|---|
| `done` | umgesetzt und verifiziert |
| `in-progress` | Teile fehlen |
| `planned` | entschieden, noch nicht begonnen |
| `dropped` | verworfen (Begründung in ADR/Ticket) |

## Register

| Feature | Status | Plan | Nachweis / Ticket | ADR |
|---|---|---|---|---|
| Konzeption, Naming, Roadmap | done | §1–5 | dieser Stand | 0001–0005 |
| Fork Core/Host/webui nach sopi-devkit | planned | v0.1 | — | 0005 |
| `devkit.yaml` Schema v1 + `config validate` | planned | v0 | — | 0002 |
| AuthProvider `dev-endpoint`/`none`, Kontext-Slots | planned | v0 | — | 0002 |
| CLI/TUI `devkit`: up/down/nuke/doctor/open/serve/scenarios | planned | v0 | — | 0003 |
| Szenario-Engine generisch (doc+op, verify, Blöcke, data, signal, mail) | planned | v0 | — | 0005 |
| WebUI: Explorer, Calls, History, `.http`-Export, Doku | planned | v0 | — | 0003 |
| Release-Kanal: CI-Builds, sha/latest-Tags, Checksummen | planned | v0 | — | 0001 |
| `devkit update` + Start-Check | planned | v0 | — | 0004 |
| orga-Migration: `orga-app-devkit` → Config-Repo | planned | v0 | — | 0005 |
| `devkit setup` + KeyVault → user-secrets/`.env` (envx) | planned | v0.1 | — | (bei Umsetzung) |
| `devkit tunnel` (ssh-VMs aus Config) | planned | v0.2 | — | (bei Umsetzung) |
| AuthProvider `entra` (Real-Env in der Workbench) | planned | später | — | (offen) |

## Pflege

- Neues Feature → Zeile mit `planned`; Statuswechsel nur mit Beleg (Ticket, Befehl, Lauf).
- Details stehen in Plan, ADR, Ticket und Progress — dieses Register fasst nur zusammen.
