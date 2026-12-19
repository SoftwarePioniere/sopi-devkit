# T-0004 — GitHub Actions: CI und Release (Single-File + SHA-256 + latest/sha)

- Status: in-progress
- Größe: M
- ADR: `docs/adr/0001-kommando-devkit-als-self-contained-single-file.md`, `docs/adr/0004-update-check-statt-auto-update.md`
- Abhängig von: T-0003
- Betrifft: `.github/workflows/`

## Ziel

Jeder Push/PR baut und testet; ein Tag `v*` (oder Dispatch) erzeugt pro Plattform ein
ZIP mit `devkit` + `DevKit.Host`, publiziert es als GitHub-Release mit SHA-256-Liste und
zieht die Tags `latest` und `sha-<7>` (ADR 0001/0004). `devkit update` verifiziert
gegen genau diese Prüfsummen.

## Umsetzung

1. `ci.yml` — build, test, webui typecheck+build, linux-Single-File-Smoke.
2. `release.yml` — Matrix (linux-x64/osx-arm64/win-x64): WebUI bauen, beide Projekte
   self-contained single-file publishen, ZIP schnüren, SHA-256 sammeln, Release + Tags.

## Akzeptanzkriterien

- [x] `ci.yml` und `release.yml` angelegt, `run: |`-Blöcke und Version-Logik korrekt
      (Input > `v*`-Tag > `sha-<7>`).
- [x] Release-Body = `SHA256SUMS.txt` (Format `<hash>  <name>`, vom Updater geparst).
- [x] Nur `v*`-Tags ziehen `latest`/`sha-<7>` (Dispatch-Test-Releases bleiben ohne).
- [x] Ausführen auf GitHub und gepushte Release-Assets mit Download + SHA bestätigen.
      (CI grün; Release-Run 50508341279 grün nach Fix des `v`-Präfix-Bugs; Download + SHA-256
      am 2026-12-19 verifiziert. Hinweis: v0.1.0 enthielt die SPA noch nicht — Fix im Code,
      Auslieferung mit v0.1.1.)

## Verifikation

```bash
# lokal: Struktur prüfen (kein Runner)
python3 -c "import yaml,glob; [yaml.safe_load(open(f)) for f in glob.glob('.github/workflows/*.yml')]; print('ok')"
# auf GitHub (nach Remote):
gh workflow list && gh run list --limit 3
gh release view <tag> --json tagName,assets,body   # Assets + SHA-256-Zeilen
```

Erwartetes Ergebnis: lokal `workflows yaml ok`; auf GitHub ein grüner CI-Lauf pro Push
und ein Release mit drei `.zip`-Assets plus `SHA256SUMS.txt` nach einem `v*`-Tag.

## Notizen

- **Blocker für die letzte AC:** Für diese Umgebung ist kein Git-Remote konfiguriert
  (`git remote -v` in `sopi-devkit` leer, `gh` nicht angemeldet). Die Workflows sind
  geschrieben, können hier aber nicht ausgelöst werden. Ausführen und Abnahme gehören
  zum ersten Lauf nach Remote-Einrichtung (`gh repo create`/`git remote add` + Push).
