namespace DevKit.Core.Configuration;

/// <summary>
/// Konfiguration der Workbench. Alles, was das Devkit über die Außenwelt wissen muss:
/// wo die API läuft, wo Mailpit läuft und wo der Doc-Cache liegt.
/// </summary>
public sealed class DevKitOptions
{
    public const string SectionName = "DevKit";

    /// <summary>Basis-URL der ORGA-App-API (ohne Slash am Ende).</summary>
    public string ApiUrl { get; set; } = "http://localhost:7000";

    /// <summary>Route des SignalR-Hubs für <c>signal:</c> (ADR 0029), Standard aus der API.</summary>
    public string WebSocketRoute { get; set; } = "/api/websocket";

    /// <summary>
    /// Basis-URL der API, wie sie der Browser erreicht (ADR 0024 Punkt 6). Leer = <see cref="ApiUrl"/>.
    /// Im Container intern <c>http://api:8080</c>, öffentlich <c>http://localhost:7000</c>.
    /// </summary>
    public string ApiPublicUrl { get; set; } = "";

    /// <summary>Basis-URL von Mailpit (Web-UI und API).</summary>
    public string MailpitUrl { get; set; } = "http://localhost:8025";

    /// <summary>
    /// Basis-URL von Mailpit, wie sie der Browser erreicht (ADR 0024 Punkt 6).
    /// Leer = <see cref="MailpitUrl"/>.
    /// </summary>
    public string MailpitPublicUrl { get; set; } = "";

    /// <summary>Basis-URL von KurrentDB (nur für den Link im Dienste-Panel).</summary>
    public string KurrentDbUrl { get; set; } = "http://localhost:2113";

    /// <summary>
    /// Observability-UIs (ADR 0042). Leer = Standard bzw. <c>ZIPKIN_UI_URL</c>,
    /// <c>SEQ_UI_URL</c>; die Checks melden ohne laufendes <c>obs</c> nur <c>warn</c>.
    /// </summary>
    public string ZipkinUiUrl { get; set; } = "";

    public string SeqUiUrl { get; set; } = "";

    /// <summary>Verzeichnis für den OpenAPI-Cache (offline-fähig, ADR 0005).</summary>
    public string CacheDir { get; set; } = ".data/openapi-cache";

    /// <summary>Datei mit dem zuletzt gewählten Benutzer/Mandanten.</summary>
    public string StateFile { get; set; } = ".data/workbench-state.json";

    /// <summary>Datei mit der letzten Mandantenwahl je Szenario (ADR 0018).</summary>
    public string ScenarioDefaultsFile { get; set; } = ".data/scenario-defaults.json";

    /// <summary>Verzeichnis mit Szenarien und Blöcken (YAML, ADR 0001).</summary>
    public string ScenariosDir { get; set; } = "scenarios";

    /// <summary>Verzeichnis für abgeschlossene Läufe (JSON-Reports).</summary>
    public string RunDir { get; set; } = ".data/runs";

    /// <summary>Katalog der Dev-Benutzer — dieselbe Datei, die die API mountet (ADR 0007).</summary>
    public string UsersFile { get; set; } = "users/dev-users.json";

    /// <summary>Cache-Dauer für die Mandanten-Liste.</summary>
    public int MandantenCacheSeconds { get; set; } = 60;

    /// <summary>Anzahl der Calls, die die History behält.</summary>
    public int HistorySize { get; set; } = 200;

    /// <summary>Anzahl der System-Calls (Health/Diagnose), die ein eigener Ring behält (ADR 0047).</summary>
    public int SystemHistorySize { get; set; } = 50;

    /// <summary>Header, die der Host bei jedem Call setzt (Explorer-Vertrag, Plan 6.1).</summary>
    public string ClientVersion { get; set; } = "v2";

    // ---- Herkunft: devkit.yaml (ADR 0002). Defaults = orga-Konvention, damit ein
    // minimales devkit.yaml den Fork-Stand reproduziert; Projekte überschreiben. ----

    /// <summary>GET-Endpoint des Benutzerkatalogs gegen <see cref="ApiUrl"/>.</summary>
    public string UsersUrl { get; set; } = "/dev/auth/users";

    /// <summary>POST-Endpoint für Dev-Tokens gegen <see cref="ApiUrl"/>.</summary>
    public string TokenUrl { get; set; } = "/dev/auth/token";

    /// <summary>Auth-Provider (<c>dev-endpoint</c> oder <c>none</c>).</summary>
    public string AuthProvider { get; set; } = "dev-endpoint";

    /// <summary>Token-Benutzer für System-Calls ohne gewählten Kontext.</summary>
    public string DefaultUser { get; set; } = "";

    /// <summary>URL des Dokument-Katalogs gegen <see cref="ApiUrl"/>.</summary>
    public string OpenApiIndexUrl { get; set; } = "/swaggerdocs";

    /// <summary>URL-Muster je Dokument; <c>{name}</c> = voller Name (z. B. <c>admin-v2</c>).</summary>
    public string OpenApiDocUrl { get; set; } = "/openapi/{name}.json";

    /// <summary>Suffix unterstützter Dokumente (orga-ADR 0005: <c>-v2</c>).</summary>
    public string OpenApiSuffix { get; set; } = "-v2";

    /// <summary>Optionales Regex, das den Dokument-Katalog zusätzlich einschränkt.</summary>
    public string? OpenApiFilter { get; set; }

    /// <summary>Pfad des API-Health-Endpoints (Doctor/Statusampel).</summary>
    public string ApiHealthPath { get; set; } = "/health";

    /// <summary>Header, die der Host zusätzlich bei jedem Call setzt (aus api.headers).</summary>
    public Dictionary<string, string> ApiHeaders { get; set; } = [];

    /// <summary>Projektnamen für Titel, User-Agent und Statusmeldungen (aus project.name).</summary>
    public string ProjectName { get; set; } = "devkit";

    /// <summary>Vorlage für neu angelegte Kontext-Ids in Szenarien (aus scenarios.newContextTemplate).</summary>
    public string NewContextTemplate { get; set; } = "szn-{{run.short}}";

    /// <summary>
    /// API-Adresse für Browser-Links: <see cref="ApiPublicUrl"/>, sonst <see cref="ApiUrl"/>
    /// (ADR 0024 Punkt 6). Ohne Slash am Ende.
    /// </summary>
    public string EffectiveApiPublicUrl => TrimmedOr(ApiPublicUrl, ApiUrl);

    /// <summary>
    /// Mailpit-Adresse für Browser-Links: <see cref="MailpitPublicUrl"/>, sonst <see cref="MailpitUrl"/>
    /// (ADR 0024 Punkt 6). Ohne Slash am Ende.
    /// </summary>
    public string EffectiveMailpitPublicUrl => TrimmedOr(MailpitPublicUrl, MailpitUrl);

    private static string TrimmedOr(string preferred, string fallback) =>
        (string.IsNullOrWhiteSpace(preferred) ? fallback : preferred).TrimEnd('/');
}
