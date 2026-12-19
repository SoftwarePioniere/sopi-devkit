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
| Konzeption, Naming, Roadmap | done | §1–5 | Doku-Grundlage (Konstitution) | 0001–0005 |
| Fork Core/Host/webui nach sopi-devkit | done | v0 | T-0001 | 0005 |
| `devkit.yaml` Schema v1 + `config validate` | done | v0 | T-0002; `dotnet test` 14/14; `config validate` ok | 0002 |
| AuthProvider `dev-endpoint`/`none`, Kontext-Slots | done | v0 | T-0002; `ContextSlotService`, `auth.provider` | 0002, 0006 |
| CLI/TUI `devkit`: up/down/nuke/doctor/open/serve/scenarios | done | v0 | T-0003; config/up/down/nuke/doctor/scenarios real verifiziert; serve mit v0.1.1-Binary liefert SPA (200); `start <rolle>` inkl. Szenario + `open` end-to-end (T-0007), TUI-Delegation mit `-c` (T-0008), TUI-Start mit `-c`/`tui` (T-0009), Tests 21/21 | 0003 |
| Rollen-Vorbelegung + freie Kombination | done | v0 | T-0003; ComposePlanner, `start <rolle>`, TUI `frei kombinieren` | 0006 |
| Szenario-Engine generisch (doc+op, verify, Blöcke, data, signal, mail) | in-progress | v0 | T-0002 portiert; `mandant`→Kontext-Slot offen | 0005 |
| WebUI: Explorer, Calls, History, `.http`-Export, Doku | in-progress | v0 | T-0001; `npm run typecheck`+`build` ok; Vokabular via T-0005 | 0003 |
| Release-Kanal: CI-Builds, sha/latest-Tags, Checksummen | done | v0 | T-0004; v0.1.0/v0.1.1/v0.1.2 veröffentlicht, SHA-256 verifiziert, SPA im Paket | 0001 |
| Installer Linux/macOS/Windows | done | v0 | v0.1.2 mit `install.sh` installiert (SHA-256 ok, `devkit v0.1.2`, `tui` in Hilfe); v0.1.1 zuvor mit `serve` → SPA 200 | 0001 |
| `devkit update` + Start-Check | done | v0 | T-0003; `UpdateCommand` SHA-256 + `UpdateProbe` Cache | 0004 |
| orga-Migration: `orga-app-devkit` → Config-Repo | planned | v0 | T-0006 | 0005 |
| `devkit setup` + KeyVault → user-secrets/`.env` (envx) | planned | v0.1 | — | (bei Umsetzung) |
| `devkit tunnel` (ssh-VMs aus Config) | planned | v0.2 | — | (bei Umsetzung) |
| AuthProvider `entra` (Real-Env in der Workbench) | planned | später | — | (offen) |

## Pflege

- Neues Feature → Zeile mit `planned`; Statuswechsel nur mit Beleg (Ticket, Befehl, Lauf).
- Details stehen in Plan, ADR, Ticket und Progress — dieses Register fasst nur zusammen.
