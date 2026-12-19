using DevKit.Cli;
using DevKit.Core.Configuration;

namespace DevKit.Tests;

/// <summary>TUI-Delegation: geladene Config wird als -c weitergegeben (T-0008).</summary>
public sealed class TuiTests
{
    private static DevKitConfig Sample() => ConfigLoader.LoadFile(Path.Combine("Fixtures", "sample", "devkit.yaml"));

    [Test]
    public async Task WithConfig_haengt_ConfigPfad_an()
    {
        var config = Sample();

        var args = Tui.WithConfig(config, "validate");

        await Assert.That(args).IsEquivalentTo(["validate", "-c", config.ConfigPath]);
        await Assert.That(Path.IsPathRooted(config.ConfigPath)).IsTrue();
    }

    [Test]
    public async Task WithConfig_ohne_Argumente_liefert_nur_ConfigPfad()
    {
        var config = Sample();

        var args = Tui.WithConfig(config);

        await Assert.That(args).IsEquivalentTo(["-c", config.ConfigPath]);
    }
}
