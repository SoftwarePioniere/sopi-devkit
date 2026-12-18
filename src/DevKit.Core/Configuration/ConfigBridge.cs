namespace DevKit.Core.Configuration;

/// <summary>
/// Übersetzt <c>devkit.yaml</c> (<see cref="DevKitConfig"/>) in die Laufzeit-Sicht der
/// Engine (<see cref="DevKitOptions"/>). Alle Außenwelt-Werte kommen hierher — die
/// Engine selbst kennt keine Projektannahmen mehr (ADR 0002).
/// </summary>
public static class ConfigBridge
{
    public static void Apply(DevKitOptions options, DevKitConfig config)
    {
        options.ProjectName = config.Project.Name;
        options.ApiUrl = Trim(config.Api.BaseUrl);
        options.ApiPublicUrl = Trim(config.Api.PublicBaseUrl);
        options.ApiHealthPath = EnsureSlash(config.Api.HealthPath);

        options.AuthProvider = config.Auth.Provider;
        options.UsersUrl = config.Auth.UsersUrl is { Length: > 0 } u ? EnsureSlash(u) : "";
        options.TokenUrl = config.Auth.TokenUrl is { Length: > 0 } t ? EnsureSlash(t) : "";
        options.DefaultUser = ResolveDefaultUser(config);

        options.OpenApiIndexUrl = EnsureSlash(config.Api.OpenApi.IndexUrl);
        options.OpenApiDocUrl = config.Api.OpenApi.DocUrl;
        options.OpenApiSuffix = string.IsNullOrWhiteSpace(config.Api.OpenApi.Suffix) ? "-v2" : config.Api.OpenApi.Suffix;
        options.OpenApiFilter = config.Api.OpenApi.Filter;

        foreach (var (name, value) in config.Api.Headers)
            options.ApiHeaders[name] = value;
        if (options.ApiHeaders.TryGetValue("X-Client-Version", out var version) && !string.IsNullOrWhiteSpace(version))
            options.ClientVersion = version;

        options.ScenariosDir = config.Resolve(config.Scenarios.Path);
        options.NewContextTemplate = string.IsNullOrWhiteSpace(config.Scenarios.NewContextTemplate)
            ? "szn-{{run.short}}"
            : config.Scenarios.NewContextTemplate;

        if (config.Features.Mailpit is { } mailpit)
        {
            options.MailpitUrl = Trim(mailpit.Url);
            options.MailpitPublicUrl = Trim(mailpit.PublicUrl);
        }
        else
        {
            options.MailpitUrl = "";
            options.MailpitPublicUrl = "";
        }

        // Daten liegen im Config-Repo (wie beim Fork): .data unterhalb von devkit.yaml.
        var data = config.Resolve(config.Data.Dir);
        options.CacheDir = Path.Combine(data, "openapi-cache");
        options.StateFile = Path.Combine(data, "workbench-state.json");
        options.ScenarioDefaultsFile = Path.Combine(data, "scenario-defaults.json");
        options.RunDir = Path.Combine(data, "runs");
        options.UsersFile = config.Auth.UsersFile is { Length: > 0 } f ? config.Resolve(f) : "";
        options.WebSocketRoute = config.Api.WebSocketRoute ?? "";

        if (config.Context.Count > 0 && config.Context[0].CacheSeconds > 0)
            options.MandantenCacheSeconds = config.Context[0].CacheSeconds;
    }

    /// <summary>
    /// auth.defaultUser, sonst der erste Benutzer des lokalen Katalogs — entspricht dem
    /// alten hart verdrahteten „SystemAdmin“ ohne ihn festzuschreiben.
    /// </summary>
    private static string ResolveDefaultUser(DevKitConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.Auth.DefaultUser))
            return config.Auth.DefaultUser.Trim();

        if (config.Auth.UsersFile is { Length: > 0 } file)
        {
            try
            {
                var path = config.Resolve(file);
                if (File.Exists(path))
                {
                    var first = DevUserCatalogFile.ReadKeys(path).FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(first))
                        return first!;
                }
            }
            catch (Exception)
            {
                // Katalog unlesbar: DefaultUser bleibt leer, Fehler meldet der Call.
            }
        }

        return "";
    }

    private static string Trim(string value) => (value ?? "").TrimEnd('/');

    private static string EnsureSlash(string path) => path.StartsWith('/') ? path : "/" + path;
}
