# T-0006 — orga-Migration: orga-app-devkit wird Config-Repo

- Status: open
- Größe: L
- ADR: `docs/adr/0005-v0-fork-und-entorganisieren.md`
- Abhängig von: T-0003, T-0004, T-0005
- Betrifft: `../orga-app-devkit` (Zukunftsrolle)

## Ziel

`orga-app-devkit` verliert Engine, Host, SPA und `dev.sh` an `sopi-devkit` und bleibt als
reines **Config-Repo**: `devkit.yaml`, `scenarios/`, `docker/`, `users/`, Docs/Runbooks.
Die Workbench startet mit `devkit serve` aus dem installierten Tool.

## Umsetzung

1. `devkit.yaml` aus dem Sample ableiten (project/api/auth/context/scenarios/compose/
   roles/features/ports = exakt die orga-Werte; Rollen „clients-gegen-container-api",
   „api-ide").
2. `scripts/dev.sh`-Funktionsumfang gegen `devkit`-Befehle prüfen; Deckungslücken melden
   (Modi `local|online`, az-login) → eigene Tickets, nicht Orga-Code im Tool.
3. `users/`, `scenarios/`, `docker/`, `docs/` behalten; `src/`, `ui/`, `*.slnx`, `justfile`
   entfernen.

## Akzeptanzkriterien

- [ ] `devkit config validate` im orga-Repo: keine Befunde.
- [ ] Szenarien `stammdaten.minimal` + `benutzer.einladen` grün über `devkit scenarios run`.
- [ ] Workbench zeigt ~780 Operationen, Kontext-Leiste (Benutzer + Mandant aus Config).
- [ ] Runbook „Neues Feature" verweist auf `sopi-devkit`-Befehle.

## Verifikation

```bash
devkit config validate          # im orga-Repo
devkit up infra && devkit scenarios run stammdaten.minimal
curl -sS localhost:4620/api/slots | jq .
```

Erwartetes Ergebnis: validate `ok`; Szenario-Lauf `ok`; `/api/slots` meldet Primär-Slot
`Mandant`, `admin.GetMandantenListe` als Quelle.

## Risiken

- az-login / ACR-Pull (orga `dev.sh api up online`) hat kein generisches Gegenstück —
  v0 bewusst aus dem Tool gelassen; Lösung gehört in das orga-Config-Repo (Wrapper-Skript)
  oder in ein späteres sopi-Feature.

## Notizen

- orga-Regeln (kein Reset, nuke-Zielmenge, doc+op, maskierte Exports) sind bereits Tool-
  Verhalten (ADR 0007); das Config-Repo muss sie nicht mehr beschreiben, nur anwenden.
