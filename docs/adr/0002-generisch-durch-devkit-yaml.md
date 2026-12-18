# 0002 — Generisch durch `devkit.yaml`: Tool ohne Projektwissen, Config pro Projekt-Repo

- Status: accepted
- Datum: 2026-12-18
- Betrifft: `sopi-devkit` (Core, Schema), künftige Config-Repos (z. B. `orga-app-devkit`)
- Supersedes: —

## Kontext

`orga-app-devkit` enthält Projektwissen an vielen Stellen hart: Dev-Auth-Endpoints,
Mandant-Logik (`admin.GetMandantenListe`), `dev-users.json`, Ports (7000/4620/…),
Mailpit, Compose-Dateien, `dev.sh`. Ein generisches Tool für mehrere Projekte muss diese
Punkte zu Konfiguration machen. Diskutiert war außerdem das Template-Modell (Fork pro
Projekt). Die Anforderung des Menschen (2026-12-18): „jedes projekt definiert per
devkit.yaml eigene konfiguration im separaten repo mit szenarien, compose-definitionen
etc."

## Entscheidung

1. `sopi-devkit` ist **vollständig projektblind**. Alles Projektwissen steckt in einem
   Config-Repo pro Projekt, mindestens `devkit.yaml` (Schema v1, vgl. Plan §4) plus
   Szenarien, Compose-Dateien und User-Kataloge.
2. Das Tool findet die Config durch Suche von cwd aufwärts; `-c <pfad>` übersteuert.
3. `schema: 1` + mitgeliefertes JSON-Schema; `devkit config validate` prüft Schema **und**
   Semantik (Docs erreichbar, Pfade vorhanden, Ports kollisionsfrei).
4. Hart verdrahtete orga-Konzepte werden zu abstrakten Punkten:
   **AuthProvider** (`dev-endpoint|none`, später `entra`) statt Dev-Auth-Festcode;
   **Kontext-Slots** (Name, Doc+Op, JSONPath, ausführender **User** `as`, optionaler
   `fallback`-Slot) statt Mandant — der orga-Fall zeigt, warum `as` nötig ist:
   `admin.GetMandantenListe` läuft als `SystemAdmin`, nicht als gewählter Benutzer
   (`MandantenService.cs:42`), Fallback `mandanten.GetMeineMandanten` als der aktuelle;
   **Features** (mailpit u. a.) als optionale Flags; Ports aus Config.
5. Passt etwas nicht ins Schema, ist das ein Feature-Request am Tool oder ein
   Extension-Punkt — nie projektspezifischer Code im Core. Neue Sections nur gegen ein
   real nutzendes Projekt.

## Alternativen

- **Template-Repo (Fork pro Projekt)** — verworfen: Fixes müssten in alle Forks
  zurückwandern; genau das soll vermieden werden.
- **Ein Tool-Repo mit Unterordnern pro Projekt** — verworfen: koppelt Release-Zyklus des
  Tools an Projektinhalte; Projekte gehören in ihre eigenen Repos (Versionierung mit
  dem Produkt).
- **Nur CLI-Flags/Env statt Datei** — verworfen: Szenarien und Mappings sind zu
  strukturiert; eine versionierbare Datei im Projekt-Repo ist der Contract.

## Konsequenzen

- **+** Neues Projekt = neues Config-Repo, kein Tool-Release nötig.
- **+** Config-Repos sind reviewbar und versionieren mit dem Projekt.
- **−** Schema-Design wird zur Dauerverantwortung; zu spätes Generisch-Machen wäre teurer
  (deshalb v0-Reihenfolge in ADR 0005).
- **−** Zwei Port-Modelle (Config vs. Umgebung): Default-Ports bleiben Tool-Wissen,
  Überschreibung Config-Sache.
- **→** `orga-app-devkit` wird erstes Config-Repo (ADR 0005).
- **→** Doku-Regel: orga-spezifische Zusagen (z. B. `sub == Mail` im Dev-Token) stehen im
  Config-Repo, nicht im Tool.
