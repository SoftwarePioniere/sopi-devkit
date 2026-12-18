using DevKit.Core.Configuration;

namespace DevKit.Tests;

/// <summary>ConfigLoader: Fund, Interpolation, Validierung (ADR 0002, ADR 0006).</summary>
public sealed class ConfigLoaderTests
{
    private static string SamplePath =>
        Path.Combine("Fixtures", "sample", "devkit.yaml");

    [Test]
    public async Task Sample_fixture_ladt_ohne_Befunde()
    {
        var config = ConfigLoader.LoadFile(SamplePath);
        var issues = ConfigLoader.Validate(config);

        await Assert.That(issues).IsEmpty();
        await Assert.That(config.Project.Name).IsEqualTo("sample-projekt");
        await Assert.That(config.Context.Select(s => s.Name)).IsEquivalentTo(["Mandant"]);
        await Assert.That(config.Roles.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Falsche_Schema_Version_ist_Fehler()
    {
        var config = ConfigLoader.LoadFile(SamplePath);
        config.Schema = 99;

        var issues = ConfigLoader.Validate(config);

        await Assert.That(issues.Select(i => i.Code)).IsEquivalentTo(["schema"]);
    }

    [Test]
    public async Task Needs_Zyklus_wird_erkannt()
    {
        var config = ConfigLoader.LoadFile(SamplePath);
        config.Compose.Commands["infra"].Needs.Add("api"); // api braucht infra, infra braucht api

        var issues = ConfigLoader.Validate(config);

        await Assert.That(issues.Any(i => i.Code == "compose.commands.needs" && i.Severity == ConfigSeverity.Error))
            .IsTrue();
    }

    [Test]
    public async Task Rolle_mit_unbekanntem_Command_ist_Fehler()
    {
        var config = ConfigLoader.LoadFile(SamplePath);
        config.Roles.Add(new RoleSection { Name = "kaputt", Compose = ["gibt-es-nicht"] });

        var issues = ConfigLoader.Validate(config);

        await Assert.That(issues.Any(i => i.Code == "roles.compose")).IsTrue();
    }

    [Test]
    public async Task Unbekannter_DefaultUser_ist_Fehler()
    {
        var config = ConfigLoader.LoadFile(SamplePath);
        config.Auth.DefaultUser = "Niemand";

        var issues = ConfigLoader.Validate(config);

        await Assert.That(issues.Any(i => i.Code == "auth.defaultUser" && i.Severity == ConfigSeverity.Error))
            .IsTrue();
    }

    [Test]
    public async Task Slot_as_ohne_Katalogtreffer_wird_warnung()
    {
        var config = ConfigLoader.LoadFile(SamplePath);
        config.Context[0].Source.As = "Ghost";

        var issues = ConfigLoader.Validate(config);

        await Assert.That(issues.Any(i => i.Code == "context.source.as" && i.Severity == ConfigSeverity.Warning))
            .IsTrue();
    }

    [Test]
    public async Task Umgebungsvariable_wird_interpoliert()
    {
        Environment.SetEnvironmentVariable("SOPITEST_API", "http://api.example.test:9999");

        try
        {
            var tmp = Path.Combine(Path.GetTempPath(), $"devkit-test-{Guid.NewGuid():N}.yaml");
            File.WriteAllText(tmp, """
                schema: 1
                project: { name: t }
                api:
                  baseUrl: ${SOPITEST_API}

                auth: { provider: none }
                """);

            var config = ConfigLoader.LoadFile(tmp);

            await Assert.That(config.Api.BaseUrl).IsEqualTo("http://api.example.test:9999");
        }
        finally
        {
            Environment.SetEnvironmentVariable("SOPITEST_API", null);
        }
    }
}
