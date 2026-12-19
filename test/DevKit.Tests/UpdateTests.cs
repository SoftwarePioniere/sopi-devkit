using DevKit.Cli;

namespace DevKit.Tests;

/// <summary>Update-Mechanik: Versionsvergleich und Prüfsummen-Parsing (ADR 0004).</summary>
public sealed class UpdateTests
{
    [Test]
    public async Task Digest_Body_mit_Punkt_Slash_wird_richtig_gemappt()
    {
        const string body = """
            f44224c7c67d304885c00aefaa754f6c2d59464ca8c2316490252d42d1ebcc2a  ./devkit-linux-x64-v0.1.0.zip
            1fd51c17bb67701a5fcf350927f6ca0079903a70af2c7204b5db77a44e7d1b1b  devkit-osx-arm64-v0.1.0.zip
            unsinnige zeile
            """;

        var digests = UpdateCommand.ParseDigestBody(body);

        await Assert.That(digests.Count).IsEqualTo(2);
        await Assert.That(digests["devkit-linux-x64-v0.1.0.zip"]).StartsWith("f44224c7");
        await Assert.That(digests["devkit-osx-arm64-v0.1.0.zip"]).StartsWith("1fd51c17");
    }

    [Test]
    public async Task CoreVersion_schneidet_v_Praefix_PreRelease_und_Buildmetadaten()
    {
        await Assert.That(UpdateCommand.CoreVersion("v0.1.0")).IsEqualTo("0.1.0");
        await Assert.That(UpdateCommand.CoreVersion("0.1.0+abc123")).IsEqualTo("0.1.0");
        await Assert.That(UpdateCommand.CoreVersion("v0.2.0-beta.1+sha")).IsEqualTo("0.2.0");
    }

    [Test]
    public async Task CoreVersion_laesst_sha_Pins_ganz()
    {
        await Assert.That(UpdateCommand.CoreVersion("sha-9e28018")).IsEqualTo("sha-9e28018");
        await Assert.That(UpdateCommand.CoreVersion("sha-9e28018+meta")).IsEqualTo("sha-9e28018");
    }
}
