using System.IO;
using Content.Server._WG.ConfigGuard;
using NUnit.Framework;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;

namespace Content.Tests._WG.ConfigGuard;

/// <summary>Which config file is checked, and which files stop the server.</summary>
[TestFixture]
[TestOf(typeof(WGConfigGuard))]
public sealed class WGConfigGuardTest : ContentUnitTest
{
    private string _path = default!;

    [SetUp]
    public void SetUpFile()
    {
        _path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    }

    [TearDown]
    public void DeleteFile()
    {
        File.Delete(_path);
    }

    [TestCase("[mono.cleanup]\nenabled = true\n[mono]\nother = 1\n", TestName = "TableAfterItsSubtable")]
    [TestCase("[database]\nengine = \"postgres\n", TestName = "UnclosedString")]
    [TestCase("[database\nengine = \"postgres\"\n", TestName = "UnclosedTable")]
    [TestCase("[game]\nhostname = \"a\"\nhostname = \"b\"\n", TestName = "DuplicateKey")]
    [TestCase("[game]\nhostname = [1, 2]\n", TestName = "ArrayValue")]
    public void BadConfigIsAnError(string text)
    {
        File.WriteAllText(_path, text);
        Assert.That(GetError(), Is.Not.Null);
    }

    [TestCase("[database]\nengine = \"postgres\"\n[mono]\nother = 1\n[mono.cleanup]\nenabled = true\n", TestName = "ValidTables")]
    [TestCase("# nothing set\n", TestName = "OnlyComments")]
    [TestCase("", TestName = "EmptyFile")]
    public void GoodConfigIsNoError(string text)
    {
        File.WriteAllText(_path, text);
        Assert.That(GetError(), Is.Null);
    }

    [Test]
    public void UnreadableConfigIsAnError()
    {
        using var held = new FileStream(_path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        Assert.That(GetError(), Is.Not.Null);
    }

    [Test]
    public void MissingConfigIsNoError()
    {
        Assert.That(GetError(), Is.Null);
    }

    [Test]
    public void ConfigPathFollowsTheArguments()
    {
        var dir = Path.GetTempPath();
        var fallback = Path.GetFullPath(Path.Combine(dir, "server_config.toml"));

        Assert.Multiple(() =>
        {
            Assert.That(WGConfigGuard.GetConfigPath([], dir), Is.EqualTo(fallback));
            Assert.That(WGConfigGuard.GetConfigPath(["--config-file"], dir), Is.EqualTo(fallback));
            Assert.That(WGConfigGuard.GetConfigPath(["--cvar", "--config-file", "x"], dir), Is.EqualTo(fallback));
            Assert.That(WGConfigGuard.GetConfigPath(["--config-file", "a.toml", "--data-dir", "d", "--config-file", "b.toml"], dir),
                Is.EqualTo("b.toml"));
        });
    }

    private System.Exception GetError()
    {
        return WGConfigGuard.GetConfigError(_path, IoCManager.Resolve<IConfigurationManager>());
    }
}
