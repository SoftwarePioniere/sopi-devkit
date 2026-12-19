using DevKit.Core;
using DevKit.Core.Configuration;
using DevKit.Host.Endpoints;

var builder = WebApplication.CreateBuilder(args);

// Der Host kennt kein Projekt: devkit.yaml kommt per --config, DEVKIT_CONFIG oder
// Suche aus dem Arbeitsverzeichnis (CLI setzt die Variable beim Start).
var config = LoadDevKitConfig(args);

builder.WebHost.UseUrls($"http://localhost:{config.Ports.Host}");

builder.Services.AddDevKitEngine(builder.Configuration, config);
builder.Services.AddProblemDetails();

// CORS für die SPA: produktiv Host-Port, Entwicklung Vite-Dev-Server (Host-Port + 1).
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(
        $"http://localhost:{config.Ports.Host}",
        $"http://127.0.0.1:{config.Ports.Host}",
        $"http://localhost:{config.Ports.Host + 1}",
        $"http://127.0.0.1:{config.Ports.Host + 1}")
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

app.UseCors();
app.UseMiddleware<DevKitExceptionMiddleware>();

// wwwroot: im Quellbaum/Dev-Lauf der WebRoot des Projekts; im Release liegt der
// gebaute SPA-Ordner neben dem Host-Binary (Single-File-Bundles haben keinen WebRoot-Pfad).
var wwwRoot = ResolveWebRoot(app.Environment);

app.MapDevKitEndpoints();
app.MapApiEndpoints();
app.MapScenarioEndpoints();
app.MapNotificationEndpoints();

if (wwwRoot is not null)
{
    var files = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(wwwRoot);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
    app.MapFallbackToFile("index.html", new StaticFileOptions { FileProvider = files });
}
else
{
    app.MapFallback(() => Results.Text(
        $$"""
        Die Workbench-SPA ist nicht eingebettet.

            devkit serve                 nutzt das neben dem Binary liegende wwwroot
            cd webui && npm run dev      Entwicklung mit Hot-Reload → http://localhost:{{config.Ports.Host + 1}}
        """,
        "text/plain"));
}

app.Run();
return;

static string? ResolveWebRoot(IWebHostEnvironment environment)
{
    foreach (var candidate in new[]
    {
        environment.WebRootPath,
        Path.Combine(AppContext.BaseDirectory, "wwwroot"),
    })
    {
        if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(Path.Combine(candidate, "index.html")))
            return candidate;
    }

    return null;
}

static DevKitConfig LoadDevKitConfig(string[] args)
{
    var explicitPath =
        args.FirstOrDefault(a => a.StartsWith("--config=", StringComparison.Ordinal))?.Split('=', 2)[1]
        ?? Environment.GetEnvironmentVariable("DEVKIT_CONFIG");

    if (!string.IsNullOrWhiteSpace(explicitPath))
    {
        var file = Directory.Exists(explicitPath)
            ? Path.Combine(explicitPath, DevKitConfig.FileName)
            : explicitPath;

        if (!File.Exists(file))
        {
            Console.Error.WriteLine($"DEVKIT_CONFIG/--config zeigt ins Leere: {file}");
            Environment.Exit(2);
        }

        return ConfigLoader.LoadFile(file);
    }

    try
    {
        return ConfigLoader.Load(null);
    }
    catch (Exception ex) when (ex is FileNotFoundException or InvalidDataException)
    {
        Console.Error.WriteLine(ex.Message);
        Environment.Exit(2);
        throw; // unerreichbar
    }
}
