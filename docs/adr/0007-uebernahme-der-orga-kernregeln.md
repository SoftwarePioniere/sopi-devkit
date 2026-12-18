# 0007 — Übernahme der orga-Kernregeln: nuke-Zielmenge, kein Reset, doc+op, maskierte Exports

- Status: accepted
- Datum: 2026-12-18
- Betrifft: `sopi-devkit` (CLI, Core), alle Config-Repos
- Supersedes: — (Übernahme gemäß [0005](0005-v0-fork-und-entorganisieren.md) Punkt 4)

## Kontext

Der Vorgänger hat vier Regeln über ADRs und Runbooks hart erprobt:
kein Reset-Endpoint (orga-ADR 0004), `nuke` nur fürs eigene Compose-Projekt und
gestoppt zurücklassend (orga-ADR 0045), Szenario-Schritte über `doc`+`op` der
OpenAPI-Dokumente (orga-ADR 0005/0011) und maskierte Tokens in `.http`-Exports
(orga-ADR 0010/0020-Muster). Ein generisches Tool darf diese Sicherheitseigenschaften
nicht dem Zufall einzelner Configs überlassen.

## Entscheidung

1. Diese Regeln sind **Kernverhalten** von `sopi-devkit` und nicht abschaltbar:
   - `devkit nuke` entfernt ausschließlich Container/Volumes des in `project.composeProject`
     genannten Compose-Projekts plus das Datenverzeichnis (`data.dir`); kein host-weites
     Prune; danach bleibt alles gestoppt.
   - Es gibt keinen Reset-Endpoint; Reset heißt: `nuke` und neu starten.
   - Szenario-Schritte adressieren Operationen über `doc`+`op`; mutierende Schritte
     verfehlen ohne `verify` die Parser-Regeln des Forks (unverändert übernommen).
   - `.http`-Exporte und Run-Artefakte maskieren Tokens.
2. Die Suffix-/Dokumentkonvention (`-v2`, `/swaggerdocs`, `/openapi/{name}.json`) ist nur noch
   **Default** des Schemas (übersteuerbar), kein Code-Zwang — die Regeln 1–4 sind es.

## Alternativen

- **Regeln dem Config-Autor überlassen** — verworfen: ein vergessenes `composeProject`
  würde `nuke` auf fremde Container loslassen; genau der Fehlerfall aus orga-ADR 0045.
- **Regeln als optionale Features** — verworfen: Sicherheitsoptionen, die man abschalten
  kann, werden abgeschaltet.

## Konsequenzen

- **+** Zerstörungsgrenze und Token-Maske sind Tool-Zusagen, in jedem Config-Repo gleich.
- **−** `nuke` ohne `project.composeProject` nutzt `project.name` — Configs sollten das
  Feld trotzdem explizit setzen (Warnung denkbar, nicht umgesetzt).
- **→** `devkit config validate` prüft die Zusammensetzung; `nuke` gibt die Zielmenge vor
  dem Löschen aus (CLI-Ticket T-0003, verifiziert per Docker-Lauf).
