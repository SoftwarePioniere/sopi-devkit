# ADRs — sopi-devkit

Architekturentscheidungen. Regeln (übernommen aus `orga-app-devkit`):

- **Doku vor Code**: neue Entscheidung hier als ADR anlegen (`proposed`), bei Umsetzung
  auf `accepted` setzen.
- **ADRs werden nie umgeschrieben**, nur `superseded by NNNN`; diesen Index mitpflegen.
- Übernommene Entscheidungen aus dem Vorgänger (`../orga-app-devkit/docs/adr/`) bekommen
  hier ein eigenes ADR mit Verweis (Nummern des Vorgängers sind mit `orga:` markiert).

| Nr. | Titel | Status | Datum |
|---|---|---|---|
| [0001](0001-kommando-devkit-als-self-contained-single-file.md) | Kommando `devkit`, Verteilung als .NET self-contained Single-File | accepted | 2026-12-18 |
| [0002](0002-generisch-durch-devkit-yaml.md) | Generisch durch `devkit.yaml`: Tool ohne Projektwissen, Config pro Projekt-Repo | accepted | 2026-12-18 |
| [0003](0003-tui-orchestrator-webui-workbench.md) | TUI = Orchestrator, WebUI = Workbench | accepted | 2026-12-18 |
| [0004](0004-update-check-statt-auto-update.md) | Update-Check + `devkit update` statt stiller Auto-Updates | accepted | 2026-12-18 |
| [0005](0005-v0-fork-und-entorganisieren.md) | v0 = Fork und Entorganisieren; neue Features erst danach | accepted | 2026-12-18 |
| [0006](0006-rollen-als-vorbelegung-freie-kombinationen.md) | Rollen als Vorbelegung, freie Feature-Kombinationen im TUI | accepted | 2026-12-18 |
| [0007](0007-uebernahme-der-orga-kernregeln.md) | Übernahme der orga-Kernregeln: nuke-Zielmenge, kein Reset, doc+op, maskierte Exports | accepted | 2026-12-18 |

## Nächste Erwartungen (aus dem Plan abgeleitet, je ein ADR bei Umsetzung)

- Übernahme orga-Regeln: kein Reset-Endpoint (orga:0004), nuke-Zielmenge (orga:0045),
  dokumentgetriebene Szenarios (orga:0005/0011), Token-Maskierung in Exports (orga:0010).
- Schema-Erweiterungen: `environments`/KeyVault (v0.1), `tunnel` (v0.2), AuthProvider
  `entra` (später).
