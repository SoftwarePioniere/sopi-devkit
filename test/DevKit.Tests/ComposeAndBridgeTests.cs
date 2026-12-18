using DevKit.Core.Configuration;

namespace DevKit.Tests;

/// <summary>needs-Graph: Rollen und freie Kombination durch dieselbe Maschine (ADR 0006).</summary>
public sealed class ComposePlannerTests
{
    private static DevKitConfig Sample() => ConfigLoader.LoadFile(Path.Combine("Fixtures", "sample", "devkit.yaml"));

    [Test]
    public async Task Einzelner_Command_zieht_Needs_vorweg()
    {
        var plan = ComposePlanner.Expand(Sample(), ["api"]);

        await Assert.That(plan).IsEquivalentTo(["infra", "api"]);
    }

    [Test]
    public async Task Freie_Kombination_liefert_stabile_Totalordnung()
    {
        var plan = ComposePlanner.Expand(Sample(), ["obs", "api"]);

        await Assert.That(plan).IsEquivalentTo(["infra", "api", "obs"]);
    }

    [Test]
    public async Task Unbekannter_Command_fliegt()
    {
        await Assert.ThrowsAsync<InvalidDataException>(
            () => Task.FromResult(ComposePlanner.Expand(Sample(), ["phantom"])));
    }

    [Test]
    public async Task Rolle_ist_nur_Vorbelegung_auf_dieselbe_Maschine()
    {
        var config = Sample();
        var role = config.Roles.First(r => r.Name == "mit-api");
        var plan = ComposePlanner.Expand(config, role.Compose);

        await Assert.That(plan).IsEquivalentTo(["infra", "api"]);
    }
}

/// <summary>ConfigBridge: devkit.yaml wird Laufzeit-Sicht der Engine (ADR 0002).</summary>
public sealed class ConfigBridgeTests
{
    [Test]
    public async Task Bridge_uebersetzt_urls_und_header()
    {
        var config = ConfigLoader.LoadFile(Path.Combine("Fixtures", "sample", "devkit.yaml"));
        var options = new DevKitOptions();

        ConfigBridge.Apply(options, config);

        await Assert.That(options.AuthProvider).IsEqualTo("dev-endpoint");
        await Assert.That(options.UsersUrl).IsEqualTo("/dev/auth/users");
        await Assert.That(options.OpenApiIndexUrl).IsEqualTo("/swaggerdocs");
        await Assert.That(options.ClientVersion).IsEqualTo("v2"); // aus api.headers X-Client-Version
        await Assert.That(options.DefaultUser).IsEqualTo("SystemAdmin");
    }

    [Test]
    public async Task Leerer_defaultUser_faellt_auf_ersten_Katalogbenutzer_zurueck()
    {
        var config = ConfigLoader.LoadFile(Path.Combine("Fixtures", "sample", "devkit.yaml"));
        config.Auth.DefaultUser = "";
        var options = new DevKitOptions();

        ConfigBridge.Apply(options, config);

        await Assert.That(options.DefaultUser).IsEqualTo("SystemAdmin");
    }

    [Test]
    public async Task Mailpit_aus_erscheint_als_leere_url()
    {
        var config = ConfigLoader.LoadFile(Path.Combine("Fixtures", "sample", "devkit.yaml"));
        config.Features.Mailpit = null;
        var options = new DevKitOptions();

        ConfigBridge.Apply(options, config);

        await Assert.That(options.MailpitUrl).IsEmpty();
    }
}
