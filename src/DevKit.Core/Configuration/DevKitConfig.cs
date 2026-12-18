namespace DevKit.Core.Configuration;

/// <summary>
/// Die gesamte Außenwelt des Devkits kommt aus <c>devkit.yaml</c> (ADR 0002).
/// Defaulte entsprechen dem historischen orga-Aufbau, damit ein minimales
/// <c>devkit.yaml</c> ohne Sections dasselbe Ergebnis liefert wie der Fork-Stand;
/// jedes Projekt überschreibt, was es anders macht.
/// </summary>
public sealed class DevKitConfig
{
    public const int CurrentSchema = 1;
    public const string FileName = "devkit.yaml";

    /// <summary>Schema-Version der Datei (Versionsvertrag Tool ↔ Config-Repo).</summary>
    public int Schema { get; set; } = CurrentSchema;

    public ProjectSection Project { get; set; } = new();
    public ApiSection Api { get; set; } = new();
    public AuthSection Auth { get; set; } = new();
    public ScenariosSection Scenarios { get; set; } = new();
    public ComposeSection Compose { get; set; } = new();

    /// <summary>Rollen-Vorbelegungen (ADR 0006); freie Kombination über compose.commands bleibt möglich.</summary>
    public List<RoleSection> Roles { get; set; } = [];
    public FeaturesSection Features { get; set; } = new();
    public PortsSection Ports { get; set; } = new();
    public DataSection Data { get; set; } = new();

    /// <summary>Kontext-Slots (ersetzt Mandant-Hardcoding, ADR 0002 Punkt 4). Leere Liste = kein Slot.</summary>
    public List<ContextSlotSection> Context { get; set; } = [];

    /// <summary>Absolutes Verzeichnis, das devkit.yaml enthält (Basis für relative Pfade).</summary>
    public string ConfigRoot { get; set; } = "";

    /// <summary>Absolute Pfad der geladenen devkit.yaml (leer bei reinem Default-Objekt).</summary>
    public string ConfigPath { get; set; } = "";

    /// <summary>Relativen Pfad gegen <see cref="ConfigRoot"/> lösen.</summary>
    public string Resolve(string relative) =>
        Path.IsPathRooted(relative) || string.IsNullOrEmpty(ConfigRoot)
            ? relative
            : Path.GetFullPath(Path.Combine(ConfigRoot, relative));
}

public sealed class ProjectSection
{
    /// <summary>Anzeigename des Projekts (Workbench-Titel, Runbook-Texte).</summary>
    public string Name { get; set; } = "devkit";

    /// <summary>Compose-Projektname — Zielmenge für <c>nuke</c> (orga-ADR 0045).</summary>
    public string ComposeProject { get; set; } = "";
}

public sealed class ApiSection
{
    /// <summary>Basis-URL der Projekt-API (ohne Slash am Ende).</summary>
    public string BaseUrl { get; set; } = "http://localhost:7000";

    /// <summary>URL, wie der Browser die API erreicht; leer = <see cref="BaseUrl"/>.</summary>
    public string PublicBaseUrl { get; set; } = "";

    /// <summary>Pfad des Health-Endpoints (Doctor, Statusampel).</summary>
    public string HealthPath { get; set; } = "/health";

    /// <summary>Header, die der Host bei jedem Call setzt (z. B. Client-Version).</summary>
    public Dictionary<string, string> Headers { get; set; } = new();

    /// <summary>SignalR-Route für <c>signal:</c>-Schritte; leer = Signale deaktiviert.</summary>
    public string? WebSocketRoute { get; set; } = "/api/websocket";

    /// <summary>JSON-Debug-Ansicht der WebSocket-Signale (orga: <c>/api/websockets</c>); null = aus.</summary>
    public string? WebsocketsPath { get; set; } = "/api/websockets";

    /// <summary>JSON-Debug-Ansicht der Push-Benachrichtigungen (orga: <c>/api/pushnotifications</c>); null = aus.</summary>
    public string? PushNotificationsPath { get; set; } = "/api/pushnotifications";

    public OpenApiSection OpenApi { get; set; } = new();

    public string EffectivePublicBaseUrl =>
        (string.IsNullOrWhiteSpace(PublicBaseUrl) ? BaseUrl : PublicBaseUrl).TrimEnd('/');
}

public sealed class OpenApiSection
{
    /// <summary>URL des Dokument-Katalogs (liefert Dokumentnamen, z. B. als <c>/swaggerdocs</c>).</summary>
    public string IndexUrl { get; set; } = "/swaggerdocs";

    /// <summary>URL-Muster je Dokument; <c>{name}</c> ist der volle Name (z. B. <c>admin-v2</c>).</summary>
    public string DocUrl { get; set; } = "/openapi/{name}.json";

    /// <summary>Suffix unterstützter Dokumente (orga-ADR 0005: nur -v2).</summary>
    public string Suffix { get; set; } = "-v2";

    /// <summary>Optionales Regex; nur matchinge Dokumentnamen des Index werden genutzt.</summary>
    public string? Filter { get; set; }
}

public sealed class AuthSection
{
    /// <summary><c>dev-endpoint</c> (Token aus dem Projekt) oder <c>none</c> (manueller Token).</summary>
    public string Provider { get; set; } = "dev-endpoint";

    /// <summary>GET-Endpoint des Benutzerkatalogs (nur <c>dev-endpoint</c>).</summary>
    public string? UsersUrl { get; set; } = "/dev/auth/users";

    /// <summary>POST-Endpoint für Tokens; Body <c>{"user": "&lt;key&gt;"}</c> (nur <c>dev-endpoint</c>).</summary>
    public string? TokenUrl { get; set; } = "/dev/auth/token";

    /// <summary>Benutzer für System-Calls ohne gewählten Kontext (z. B. Admin-Listen).</summary>
    public string DefaultUser { get; set; } = "";

    /// <summary>Lokale Katalog-Datei (JSON, Feld <c>key</c> und optional <c>systemAdmin</c>).</summary>
    public string? UsersFile { get; set; } = "users/dev-users.json";
}

public sealed class ContextSlotSection
{
    /// <name>Anzeigename des Slots (z. B. "Mandant").</name>
    public string Name { get; set; } = "";

    /// <summary>Header, den der Host bei Calls mit dem Slot-Wert setzt; leer = kein Header.</summary>
    public string? Header { get; set; }

    /// <summary>Cache-Dauer der Werteliste in Sekunden.</summary>
    public int CacheSeconds { get; set; } = 60;

    public SlotSourceSection Source { get; set; } = new();

    /// <summary>Optional: zweiter Call, wenn der erste scheitert oder leer liefert.</summary>
    public SlotSourceSection? Fallback { get; set; }
}

public sealed class SlotSourceSection
{
    /// <summary>Dokument-Kurzname (ohne Suffix), z. B. <c>admin</c> — genau eines von Doc+Op oder Url.</summary>
    public string? Doc { get; set; }

    /// <summary>OperationId im Dokument.</summary>
    public string? Op { get; set; }

    /// <summary>Statt Doc+Op: fester Pfad gegen <c>api.baseUrl</c> (für APIs ohne Dokument).</summary>
    public string? Url { get; set; }

    /// <summary>Token-Benutzer für den Call; leer = aktuell gewählter Benutzer.</summary>
    public string? As { get; set; }

    /// <summary>Werte für Pfadparameter der Operation (Name → Wert).</summary>
    public Dictionary<string, string> Params { get; set; } = new();

    /// <summary>JSONPath auf die Ergebnisliste (eingeschränkte Syntax wie Szenario-Verify).</summary>
    public string Items { get; set; } = "$";

    /// <summary>Feldname oder JSONPath (Start mit <c>$</c>) für den Anzeigenamen des Eintrags.</summary>
    public string Label { get; set; } = "name";

    /// <summary>Feldname oder JSONPath (Start mit <c>$</c>) für den Wert des Eintrags.</summary>
    public string Value { get; set; } = "id";
}

public sealed class ScenariosSection
{
    /// <summary>Verzeichnis mit Szenario-YAML (relativ zu devkit.yaml).</summary>
    public string Path { get; set; } = "scenarios";

    /// <summary>Verzeichnis der Blöcke, relativ zum Szenario-Verzeichnis.</summary>
    public string Blocks { get; set; } = "_blocks";

    /// <summary>Vorlage für neu angelegte Kontext-Kennung (orga: szn-&lt;run&gt;).</summary>
    public string NewContextTemplate { get; set; } = "szn-{{run.short}}";
}

public sealed class ComposeSection
{
    /// <summary>Compose-Dateien, relativ zu devkit.yaml.</summary>
    public List<string> Files { get; set; } = [];

    /// <summary>Benannte Umgebungen für <c>devkit up &lt;name&gt;</c> (TUI-Menü, ADR 0003).</summary>
    public Dictionary<string, ComposeCommandSection> Commands { get; set; } = new();
}

public sealed class ComposeCommandSection
{
    public List<string> Services { get; set; } = [];
    public List<string> Profiles { get; set; } = [];

    /// <summary> Andere Compose-Commands, die vorher laufen müssen (z. B. infra).</summary>
    public List<string> Needs { get; set; } = [];
}

/// <summary>Vorbelegung für <c>devkit start &lt;rolle&gt;</c> und das TUI-Menü (ADR 0006).</summary>
public sealed class RoleSection
{
    public string Name { get; set; } = "";

    /// <summary>Compose-Commands, die für die Rolle hochkommen (needs-Graph sortiert).</summary>
    public List<string> Compose { get; set; } = [];

    /// <summary>Szenario-Id, die nach dem Start über den Host läuft (optional).</summary>
    public string? Scenario { get; set; }

    /// <summary><c>workbench</c>: nach erfolgreichem Start die Workbench-URL öffnen (optional).</summary>
    public string? Open { get; set; }
}

public sealed class FeaturesSection
{
    /// <summary>Mailpit-Integration (Prüfung + UI-Link); null = Feature aus.</summary>
    public MailpitFeatureSection? Mailpit { get; set; }

    /// <summary>
    /// Login-Abgleich Doctor/Ampel: eine Lese-Operation gegen den Katalog.
    /// null = Check aus (orga setzte ihn hart auf benutzerverwaltung.GetBenutzerListeAdmin2).
    /// </summary>
    public LoginCheckSection? LoginCheck { get; set; }

    /// <summary>Freie Dienste-Links für Doctor und Workbench (Name → URL).</summary>
    public Dictionary<string, string> Links { get; set; } = new();
}

public sealed class LoginCheckSection
{
    public string Doc { get; set; } = "";
    public string Op { get; set; } = "";

    /// <summary>Token-Benutzer; leer = auth.defaultUser.</summary>
    public string? As { get; set; }

    /// <summary>Feld mit dem Benutzer-Key (Catalog-Abgleich 1).</summary>
    public string IdField { get; set; } = "id";

    /// <summary>Feld mit der Mail (Catalog-Abgleich 2); leer = keins.</summary>
    public string? MailField { get; set; } = "mail";

    /// <summary>Boolean-Feld „hat Login“.</summary>
    public string LoginField { get; set; } = "hasLogin";
}

public sealed class MailpitFeatureSection
{
    public string Url { get; set; } = "http://localhost:8025";

    /// <summary>URL für Browser-Links; leer = <see cref="Url"/>.</summary>
    public string PublicUrl { get; set; } = "";

    public string EffectivePublicUrl => (string.IsNullOrWhiteSpace(PublicUrl) ? Url : PublicUrl).TrimEnd('/');
}

public sealed class PortsSection
{
    /// <summary>Port des Devkit-Hosts (Workbench).</summary>
    public int Host { get; set; } = 4620;
}

public sealed class DataSection
{
    /// <summary>Arbeitsverzeichnis (Caches, State, Runs); relativ zu devkit.yaml oder absolut.</summary>
    public string Dir { get; set; } = ".data";
}
