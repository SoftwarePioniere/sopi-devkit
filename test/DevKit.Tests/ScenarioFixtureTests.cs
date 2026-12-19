using System.Text.Json.Nodes;
using DevKit.Core.Scenarios;

namespace DevKit.Tests;

/// <summary>Fixture-Szenarien müssen zum aktuellen Parser-Vokabular passen (doc+op, expect).</summary>
public sealed class ScenarioFixtureTests
{
    [Test]
    public async Task Sample_minimal_ist_gueltig()
    {
        var file = Path.Combine("Fixtures", "sample", "scenarios", "sample.minimal.yaml");
        var raw = YamlJson.ParseFile(file) as JsonObject;

        await Assert.That(raw).IsNotNull();

        var scenario = ScenarioParser.Parse(raw!, file, "sample.minimal");

        await Assert.That(scenario.Id).IsEqualTo("sample.minimal");
        await Assert.That(scenario.Steps.Count).IsEqualTo(1);
        await Assert.That(scenario.Steps[0].Doc).IsEqualTo("common");
        await Assert.That(scenario.Steps[0].Op).IsEqualTo("GetIdentity");
        await Assert.That(scenario.Steps[0].Expect?.Status).IsEquivalentTo([200]);
    }
}
