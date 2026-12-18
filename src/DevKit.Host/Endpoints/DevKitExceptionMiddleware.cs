using DevKit.Core;

namespace DevKit.Host.Endpoints;

/// <summary>
/// Übersetzt <see cref="DevKitException"/> in eine Problem-Antwort, damit die SPA
/// (<c>api.ts</c>) immer <c>{ title, detail, status }</c> bekommt.
/// </summary>
public sealed class DevKitExceptionMiddleware(RequestDelegate next, ILogger<DevKitExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (DevKitException ex) when (!context.Response.HasStarted)
        {
            logger.LogWarning("{Method} {Path} → {Status}: {Message}", context.Request.Method, context.Request.Path, ex.StatusCode, ex.Message);

            context.Response.Clear();
            context.Response.StatusCode = ex.StatusCode;

            await context.Response.WriteAsJsonAsync(new
            {
                status = ex.StatusCode,
                title  = ex.StatusCode switch
                {
                    404 => "Nicht gefunden",
                    503 => "Abhängigkeit nicht erreichbar",
                    400 => "Ungültige Anfrage",
                    _   => "Fehler"
                },
                detail = ex.Message
            });
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            logger.LogError(ex, "{Method} {Path} nicht verarbeitet", context.Request.Method, context.Request.Path);

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;

            await context.Response.WriteAsJsonAsync(new
            {
                status = 500,
                title  = "Fehler",
                detail = ex.Message
            });
        }
    }
}
