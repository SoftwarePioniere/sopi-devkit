using System.Text.Json.Nodes;

namespace DevKit.Core.Scenarios;

/// <summary>Ein geladenes Szenario (inkl. Herkunft für die Anzeige).</summary>
public sealed class Scenario
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public string? Description { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public string File { get; init; } = "";

    public required MandantSpec Mandant { get; init; }

    /// <summary>Benutzer, die im Szenario vorkommen (nur Doku/Validierung gegen dev-users.json).</summary>
    public IReadOnlyList<string> Users { get; init; } = [];

    public JsonObject Params { get; init; } = [];

    /// <summary>Geparste Datenquellen aus <c>data:</c> (ADR 0028).</summary>
    public IReadOnlyDictionary<string, JsonNode?> Data { get; init; } =
        new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Deklarierte Datenpfade aus <c>data:</c>; der Katalog lädt daraus <see cref="Data"/>.</summary>
    public IReadOnlyDictionary<string, string> DataFiles { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Benutzer, der gilt, solange ein Schritt kein eigenes <c>as</c> setzt.</summary>
    public string? DefaultUser { get; init; }

    public required IReadOnlyList<ScenarioStep> Steps { get; init; }

    public string? Raw { get; init; }

    /// <summary>
    /// Kopie mit geladenen Daten; <paramref name="dataFiles"/> führt die Deklarationen inklusive der
    /// aus Blöcken übernommenen Quellen (ADR 0035).
    /// </summary>
    public Scenario WithData(
        IReadOnlyDictionary<string, JsonNode?> data,
        IReadOnlyDictionary<string, string> dataFiles) => new()
    {
        Id          = Id,
        Title       = Title,
        Description = Description,
        Tags        = Tags,
        File        = File,
        Mandant     = Mandant,
        Users       = Users,
        Params      = Params,
        Data        = data,
        DataFiles   = dataFiles,
        DefaultUser = DefaultUser,
        Steps       = Steps,
        Raw         = Raw
    };
}

/// <summary>Wie der Lauf seinen Mandanten bestimmt (ADR 0004: kein Reset).</summary>
public sealed class MandantSpec
{
    public string Mode { get; init; } = "new";

    /// <summary>Vorlage bei <c>mode: new</c>, feste Id bei <c>mode: existing</c>.</summary>
    public string? Id { get; init; }
}

/// <summary>
/// Ein Schritt. <c>Do</c> (Macro), <c>Lookup</c> und der normale Call sind dieselbe Klasse,
/// weil sie sich nur in einem Feld unterscheiden — das hält Loader und Report einfach.
/// </summary>
public sealed class ScenarioStep
{
    public string? Name { get; init; }

    /// <summary><c>do:</c> — Name eines Blocks aus <c>scenarios/_blocks</c>.</summary>
    public string? Do { get; init; }

    /// <summary><c>forEach:</c> — wiederholt den Schritt oder Block je Element eines <c>data.*</c>-Arrays.</summary>
    public ForEachSpec? ForEach { get; init; }

    /// <summary><c>signal:</c> — öffnet für den Block eine SignalR-Verbindung und prüft Live-Signale.</summary>
    public SignalSpec? Signal { get; init; }

    /// <summary>Nur einlesen, filtern, speichern.</summary>
    public LookupSpec? Lookup { get; init; }

    /// <summary>Mailbox-Prüfung über Mailpit (ADR 0006) — für Einladungen und Benachrichtigungen.</summary>
    public MailSpec? Mail { get; init; }

    /// <summary>Block überspringen, wenn dieser Lookup etwas findet (Idempotenz, ADR 0004).</summary>
    public SkipIfSpec? SkipIf { get; init; }

    public string? Doc { get; init; }

    public string? Op { get; init; }

    public Dictionary<string, string>? PathParams { get; init; }

    public Dictionary<string, string>? Query { get; init; }

    public Dictionary<string, string>? Headers { get; init; }

    public JsonNode? Body { get; init; }

    public string? RawBody { get; init; }

    public string? ContentType { get; init; }

    public ExpectSpec? Expect { get; init; }

    public Dictionary<string, string>? Save { get; init; }

    public IReadOnlyList<VerifySpec> Verify { get; init; } = [];

    /// <summary>Benutzer-Key aus <c>dev-users.json</c>.</summary>
    public string? As { get; init; }

    /// <summary><c>mode.new</c>, <c>mode.existing</c> oder ein zu rendernder Ausdruck.</summary>
    public string? When { get; init; }

    public bool ContinueOnError { get; init; }

    /// <summary>
    /// Kopie für die Plan-Expansion: <c>forEach</c> wird entfernt, der Name darf vorab gerendert sein.
    /// Alle übrigen Felder bleiben geteilt (unveränderlich).
    /// </summary>
    public ScenarioStep CloneForEach(string? name) => new()
    {
        Name            = name,
        Do              = Do,
        ForEach         = null,
        Signal          = Signal,
        Lookup          = Lookup,
        Mail            = Mail,
        SkipIf          = SkipIf,
        Doc             = Doc,
        Op              = Op,
        PathParams      = PathParams,
        Query           = Query,
        Headers         = Headers,
        Body            = Body,
        RawBody         = RawBody,
        ContentType     = ContentType,
        Expect          = Expect,
        Save            = Save,
        Verify          = Verify,
        As              = As,
        When            = When,
        ContinueOnError = ContinueOnError
    };
}

/// <summary><c>forEach</c> an einem Schritt (ADR 0028).</summary>
public sealed class ForEachSpec
{
    /// <summary>Ausdruck, der auf ein Array zeigt, z. B. <c>{{data.users}}</c>.</summary>
    public required string In { get; init; }

    /// <summary>Name der Elementvariable; Standard <c>item</c>.</summary>
    public string Item { get; init; } = "item";

    /// <summary>
    /// Ausschluss vor der Expansion: <c>Feld → [Werte]</c>; ein Element entfällt, wenn eines der
    /// Felder einem der Werte entspricht (ohne Groß-/Kleinschreibung, ADR 0035).
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? Except { get; init; }
}

/// <summary><c>signal</c> an einem <c>do:</c>-Block (ADR 0029).</summary>
public sealed class SignalSpec
{
    /// <summary>Rooms, die per <c>JoinRoom</c> abonniert werden; leer = nur direkte Nachrichten.</summary>
    public IReadOnlyList<string> Rooms { get; init; } = [];

    /// <summary>Event-Namen (<c>on</c>) je Room; leer = nur direkte Nachrichten.</summary>
    public IReadOnlyList<string> On { get; init; } = [];

    /// <summary>Erwartete Signale; <c>null</c> = keine Erwartung.</summary>
    public SignalExpect? Expect { get; init; }

    /// <summary>Signale, die nicht vorkommen dürfen; <c>null</c> = keine Prüfung.</summary>
    public SignalExpect? Absent { get; init; }

    public WaitSpec? Wait { get; init; }
}

/// <summary>Filter und Zählung für <c>expect</c>/<c>absent</c> eines Signals.</summary>
public sealed class SignalExpect
{
    public string? Room { get; init; }

    public string? On { get; init; }

    /// <summary>Methode/Event-Name, z. B. <c>Message</c>, <c>Notitfy</c> oder <c>room-on</c>.</summary>
    public string? Type { get; init; }

    /// <summary>Erwartete Trefferzahl; bei <c>absent</c> unerheblich.</summary>
    public int Count { get; init; } = 1;

    /// <summary>JSONPath → Erwartungswert auf der Nutzlast des ersten Treffers.</summary>
    public JsonObject? Assert { get; init; }
}

public sealed class LookupSpec
{
    public string? Doc { get; init; }

    public string? Op { get; init; }

    public Dictionary<string, string>? PathParams { get; init; }

    public Dictionary<string, string>? Query { get; init; }

    public JsonObject? Where { get; init; }

    public Dictionary<string, string>? Save { get; init; }

    /// <summary>Kein Treffer = Fehler (statt leerer Variablen).</summary>
    public bool Required { get; init; }
}

public sealed class SkipIfSpec
{
    public string? Doc { get; init; }

    public string? Op { get; init; }

    public Dictionary<string, string>? PathParams { get; init; }

    public Dictionary<string, string>? Query { get; init; }

    public JsonObject? Where { get; init; }
}

/// <summary>Prüfung der Mailbox über Mailpit: Empfänger, Betreff (enthält), Anzahl.</summary>
public sealed class MailSpec
{
    public string? To { get; init; }

    /// <summary>Betreff-Fragment, ohne Groß-/Kleinschreibung.</summary>
    public string? Subject { get; init; }

    /// <summary>Mindestanzahl erwarteter Mails; ohne Angabe genügt eine.</summary>
    public int Count { get; init; } = 1;

    /// <summary>Erwartet, dass <b>keine</b> passende Mail da ist.</summary>
    public bool Absent { get; init; }

    public Dictionary<string, string>? Save { get; init; }

    public WaitSpec? Wait { get; init; }
}

public sealed class ExpectSpec
{
    public IReadOnlyList<int> Status { get; init; } = [];

    public Dictionary<string, string>? Headers { get; init; }
}

/// <summary>Read-Model-Beweis nach einem mutierenden Schritt (ADR 0001).</summary>
public sealed class VerifySpec
{
    public string? Doc { get; init; }

    public string? Op { get; init; }

    public Dictionary<string, string>? Args { get; init; }

    public Dictionary<string, string>? Query { get; init; }

    public JsonObject? Where { get; init; }

    public JsonObject? Assert { get; init; }

    public bool Absent { get; init; }

    public WaitSpec? Wait { get; init; }
}

public sealed class WaitSpec
{
    public string Until { get; init; } = "pass";

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan Interval { get; init; } = TimeSpan.FromMilliseconds(250);
}
