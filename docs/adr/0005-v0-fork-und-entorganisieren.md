# 0005 — v0 = Fork und Entorganisieren; neue Features erst danach

- Status: accepted
- Datum: 2026-12-18
- Betrifft: `sopi-devkit`, `../orga-app-devkit` (Zukunftsrolle)
- Supersedes: —

## Kontext

Der bestehende Kern (Engine, Host, SPA, `dev.sh`, Szenarien) ist in `orga-app-devkit`
gebaut, verifiziert und dokumentiert (45 ADRs, ~58 Tickets). Die neuen Funktionen
(Setup/envx, KeyVault→user-secrets/`.env`, ssh-Tunnel) existieren nur als
PowerShell-Skripte in `../orga-app-tools`. Der Mensch hat den Migrationspfad gewählt
(2026-12-18, empfohlene Option): erst entkoppeln, dann erweitern.

## Entscheidung

1. **v0** forked `src/OrgaApp.DevKit.Engine` → `src/DevKit.Core`,
   `src/OrgaApp.DevKit.Host` → `src/DevKit.Host`, `ui/` → `webui/` nach `sopi-devkit`
   und **entorganisiert** nach ADR 0002 (AuthProvider, Kontext-Slots, Ports, Features,
   Config-Loader + validate). Die `dev.sh`-Orchestrierung wird CLI-Funktion.
2. Erst danach kommen **v0.1** (setup + secrets) und **v0.2** (tunnel) als neue Features
   direkt auf das generische Schema — sonst würden sie ein zweites Mal für jedes Projekt
   portiert.
3. `orga-app-devkit` wird das **erste Config-Repo** (devkit.yaml, scenarios/, docker/,
   users/, Runbooks) und friert mit dem v0-Release als produktiver Weg ein; es bleibt
   Referenz für Verhalten und Doku. Der dortige ADR-/Ticket-Workflow (Coach/
   Implementer, ADR 0015/0019 des Vorgängers) wird Vorlage für dieses Repo.
4. Übernahmewürdige orga-Entscheidungen werden zementiert, bevor Code umzieht: Reset =
   Neuaufbau ohne Reset-Endpoint (0004), nuke nur eigenes Compose-Projekt, gestoppt
   (0045), dokumentgetriebene Szenarioschritte `doc`+`op` (0005), Tokens nie im
   Export-Klartext (0010/0020-Muster). Je Übernahme ein kleines ADR in diesem Repo,
   Verweis auf das Original.

## Alternativen

- **Grüner Wiese, orga nur als Referenz** — verworfen: würde die verifizierte Engine-
  semantik (verify, Blöcke, forEach, signal, mail, SSE-Timeline) wegwerfen.
- **Erst neue Features für orga, Generisch-Machen später** — verworfen: setup/secrets/
  tunnel würden orga-fest zementiert und später ein zweites Mal portiert.

## Konsequenzen

- **+** v0 ist überwiegend Umbau mit bekanntem Zielverhalten; Verifikation = „orga läuft
  wie bisher, aber config-getrieben" (Plan §5).
- **−** Doppelphase: altes Repo läuft bis v0-Release weiter, danach zwei Doku-Orte
  (Tool-Doku vs. Config-Repo-Runbooks) — klar getrennt halten.
- **−** orga-Härte ist breiter gestreut als erwartet (Host-Endpoints, SPA-Texte,
  Doctors); Ticket-Blätterung in v0 zeigt das wahre Ausmaß.
- **→** Reihenfolge der v0-Tickets: Config/Schema → AuthProvider/Kontext → Host/SPA →
  CLI/Compose → Release-Kanal → orga-Migration.
