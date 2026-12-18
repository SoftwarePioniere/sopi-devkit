using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DevKit.Core.Configuration;

namespace DevKit.Core.Auth;

/// <summary>
/// Der aktuell in der Workbench gewählte Kontext. <c>Mandant</c> ist der Wert des
/// primären Kontext-Slots (erster Eintrag von devkit.yaml <c>context:</c>) — der
/// Feldname ist der v1-Kontrakt der SPA und wird mit der Multi-Slot-UI generalisiert.
/// </summary>
public sealed record WorkbenchContext(string User, string? Mandant);

/// <summary>
/// Merkt sich Benutzer und Mandant über Requests (und Neustarts) hinweg.
/// Eine SPA, ein Benutzer, kein Login — deshalb reicht eine kleine Datei.
/// </summary>
public sealed class WorkbenchSession(IOptions<DevKitOptions> options, ILogger<WorkbenchSession> logger)
{
    private readonly Lock _sync = new();

    private WorkbenchContext _context = null!;
    private bool _loaded;

    private string StateFile => DevKitPaths.Resolve(options.Value.StateFile, ".data/workbench-state.json");

    public WorkbenchContext Current
    {
        get
        {
            EnsureLoaded();
            lock (_sync)
                return _context;
        }
    }

    public WorkbenchContext Set(string? user, string? mandant)
    {
        EnsureLoaded();

        lock (_sync)
        {
            _context = new WorkbenchContext(
                string.IsNullOrWhiteSpace(user) ? _context.User : user.Trim(),
                string.IsNullOrWhiteSpace(mandant) ? _context.Mandant : mandant.Trim());

            Persist(_context);
            return _context;
        }
    }

    public void SetMandant(string? mandant)
    {
        EnsureLoaded();

        lock (_sync)
        {
            _context = _context with { Mandant = string.IsNullOrWhiteSpace(mandant) ? null : mandant.Trim() };
            Persist(_context);
        }
    }

    private void EnsureLoaded()
    {
        lock (_sync)
        {
            if (_loaded)
                return;

            _loaded = true;

            var fallbackUser = string.IsNullOrWhiteSpace(options.Value.DefaultUser) ? "local" : options.Value.DefaultUser.Trim();
            _context ??= new(fallbackUser, null);

            try
            {
                if (File.Exists(StateFile))
                {
                    var ctx = JsonSerializer.Deserialize<WorkbenchContext>(File.ReadAllText(StateFile));
                    if (ctx is not null && !string.IsNullOrWhiteSpace(ctx.User))
                        _context = ctx;
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning("Workbench-Kontext nicht lesbar ({File}): {Message}", StateFile, ex.Message);
            }
        }
    }

    private void Persist(WorkbenchContext context)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
            File.WriteAllText(StateFile, JsonSerializer.Serialize(context));
        }
        catch (Exception ex)
        {
            logger.LogWarning("Workbench-Kontext nicht schreibbar ({File}): {Message}", StateFile, ex.Message);
        }
    }
}
