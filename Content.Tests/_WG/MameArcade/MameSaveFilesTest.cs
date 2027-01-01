using Content.Client._WG.MameArcade;
using NUnit.Framework;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Tests._WG.MameArcade;

/// <summary>Saves use file types the engine lets a client write, and older ones still load.</summary>
[TestFixture, TestOf(typeof(MameRomLibrary))]
public sealed class MameSaveFilesTest
{
    private const string Game = "testgame";

    [Test]
    public void SavesUseAllowedNamesAndOlderOnesLoad()
    {
        var data = new VirtualWritableDirProvider();
        var library = new MameRomLibrary(data);
        var states = MameRomLibrary.Root / "states";
        var nvram = MameRomLibrary.Root / "nvram";

        library.SaveState(Game, new byte[] { 1, 2, 3 });
        library.Nvram().Save(Game, new byte[] { 4, 5 });
        Assert.That(data.Exists(states / "testgame.sav"));
        Assert.That(data.Exists(nvram / "testgame.bin"));

        data.Rename(states / "testgame.sav", states / "testgame.sta");
        data.Rename(nvram / "testgame.bin", nvram / "testgame.nv");
        Assert.That(library.HasState(Game));
        Assert.That(library.TryLoadState(Game, out var state));
        Assert.That(state, Is.EqualTo(new byte[] { 1, 2, 3 }));
        Assert.That(library.Nvram().Load(Game), Is.EqualTo(new byte[] { 4, 5 }));
    }
}
