# 0004 — Update-Check + `devkit update` statt stiller Auto-Updates

- Status: accepted
- Datum: 2026-12-18
- Betrifft: `sopi-devkit` (`src/DevKit.Cli`), GitHub Releases
- Supersedes: —

## Kontext

Anforderung des Menschen (2026-12-18): „schnelle installation, automatische updates".
Verteilt wird als self-contained Binary über GitHub Releases (ADR 0001). Stille
Hintergrund-Updates auf Arbeits- und Firmenrechnern sind ein Vertrauens- und
Admin-Problem (unbemerkter Versionswechsel, Virenscanner/EDR, offline-Netzwerke).
Der Mensch hat die moderate Variante gewählt (2026-12-18, empfohlene Option).

## Entscheidung

1. Beim Start prüft `devkit` **asynchron und gecacht** (≥ 24 h, Cache unter
   `~/.config/devkit/`) die neueste Release-Version; Hinweis am Zeilenende, niemals
   blockierend, niemals ohne Netzwerkfehler-Stille.
2. `devkit update` lädt das passende Release-Asset, verifiziert die SHA-256-Prüfsumme
   aus dem Release-Body und tauscht das eigene Binary atomar (tmp + rename,
   Plattform-Restbestände dokumentieren).
3. Opt-outs: `DEVKIT_NO_UPDATE_CHECK=1` und `--no-update-check`; Pinning über
   `sha-<7>`-Tags möglich (Nutzer lädt gezielt).
4. Der Check fragt **nur** die öffentliche Release-API ab; keine Telemetrie, keine
   Nutzerdaten im Request.

## Alternativen

- **Echtes stilles Auto-Update** — verworfen: Versionswechsel ohne Wissen des Nutzers;
  auf Firmen-Rechnern nicht vertretbar.
- **Nur scoop/brew/apt** — verworfen als Hauptweg: setzt Paketmanager-Setup voraus und
  trifft die Windows-Lastigkeitsrealität des Teams nicht; ein Packaging-Kanal bleibt als
  optionale Ergänzung möglich.

## Konsequenzen

- **+** „Immer aktuell" mit einem Befehl; Update-Pfad ist testbar und pinnbar.
- **−** Ein Update-Mechanismus ist eigener Code mit Eigenleben (Tausch während Lauf,
  Dateisperren unter Windows) — als Ticket mit Verifikation absichern.
- **→** Release-Body enthält Assetliste + SHA-256 (CI-Job aus ADR 0001).
- **→** Verhalten in `docs/runbooks/update.md` festhalten, sobald implementiert.
