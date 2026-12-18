using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using DevKit.Core.Auth;
using DevKit.Core.Calls;
using DevKit.Core.Configuration;
using DevKit.Core.Context;
using DevKit.Core.Diagnostics;
using DevKit.Core.Mailpit;
using DevKit.Core.Notifications;
using DevKit.Core.OpenApi;
using DevKit.Core.Scenarios;
using DevKit.Core.Users;

namespace DevKit.Core;

/// <summary>Registriert die Engine im Workbench-Host und im CLI — immer mit devkit.yaml im Gepäck (ADR 0002).</summary>
public static class DevKitEngineExtensions
{
    public static IServiceCollection AddDevKitEngine(
        this IServiceCollection services,
        IConfiguration configuration,
        DevKitConfig config)
    {
        services.AddSingleton(config);

        services
            .AddOptions<DevKitOptions>()
            .Bind(configuration.GetSection(DevKitOptions.SectionName))
            .PostConfigure(options => ConfigBridge.Apply(options, config))
            .ValidateOnStart();

        services
            .AddHttpClient(DocStore.ClientName)
            .ConfigureHttpClient((provider, client) =>
            {
                var options = provider.GetRequiredService<IOptions<DevKitOptions>>().Value;
                client.BaseAddress ??= new Uri(options.ApiUrl.TrimEnd('/') + "/");
                client.Timeout     =   TimeSpan.FromSeconds(120);
                client.DefaultRequestHeaders.UserAgent.ParseAdd($"sopi-devkit/1.0 ({options.ProjectName})");
            });

        services
            .AddHttpClient(MailpitClient.ClientName)
            .ConfigureHttpClient((provider, client) =>
            {
                var options = provider.GetRequiredService<IOptions<DevKitOptions>>().Value;
                client.BaseAddress ??= new Uri(options.MailpitUrl.TrimEnd('/') + "/");
                client.Timeout     =   TimeSpan.FromSeconds(15);
            });

        services.AddSingleton<DocStore>();
        services.AddSingleton<OperationIndex>();
        services.AddSingleton<DevTokenService>();
        services.AddSingleton<WorkbenchSession>();
        services.AddSingleton<ApiCallService>();
        services.AddSingleton<ContextSlotService>();
        services.AddSingleton<MailpitClient>();
        services.AddSingleton<NotificationsClient>();
        services.AddSingleton<HealthService>();
        services.AddSingleton<DevUserCatalog>();
        services.AddSingleton<ScenarioCatalog>();
        services.AddSingleton<ScenarioDefaults>();
        services.AddSingleton<RunStore>();
        services.AddSingleton<ScenarioRunner>();

        services.AddSingleton(provider => new CallHistory(
            Math.Max(10, provider.GetRequiredService<IOptions<DevKitOptions>>().Value.HistorySize),
            Math.Max(1, provider.GetRequiredService<IOptions<DevKitOptions>>().Value.SystemHistorySize)));

        return services;
    }
}
