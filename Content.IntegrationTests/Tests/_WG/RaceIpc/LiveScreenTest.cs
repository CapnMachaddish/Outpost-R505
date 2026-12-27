#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceIpc;
using Content.Server._WG.Synthetics;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.Synthetics;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceIpc;

/// <summary>An IPC changes the face on its screen, the chassis shows its own faults over it, and the character keeps its marking.</summary>
[TestFixture]
[TestOf(typeof(WGLiveScreenSystem))]
public sealed class LiveScreenTest : WolfmedGameTest
{
    private const string Own = "ScreenSmile";
    private const string Other = "ScreenFrown";

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task PicksAFaceAndKeepsTheMarking()
    {
        var map = await CreateTestMap();
        Entity<WGLiveScreenComponent> ipc = default;

        await Server.WaitAssertion(() =>
        {
            ipc = SpawnIpc(map, Own);
            var screens = SEntMan.System<WGLiveScreenSystem>();
            Assert.That(screens.TryPick(ipc, "ScreenBsod"), Is.False, "the shutdown face can be faked from the wheel.");
            Assert.That(screens.TryPick(ipc, "HumanHairAfro"), Is.False, "any marking can be put on the screen.");
            Assert.That(screens.TryPick(ipc, Other), Is.True);
            Assert.That(SharedWGLiveScreenSystem.Shown(ipc.Comp!)?.Id, Is.EqualTo(Other));
            Assert.That(WornScreen(ipc), Is.EqualTo(Own), "the character's own marking changed.");
            Assert.That(screens.TryPick(ipc, null), Is.False, "two changes in a row.");
        });

        await RunSeconds(3.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WGLiveScreenSystem>().TryPick(ipc, null), Is.True, "the wait never ends.");
            Assert.That(SharedWGLiveScreenSystem.Shown(ipc.Comp!), Is.Null);
        });
    }

    [Test]
    public async Task ShowsFaultsAndGoesBack()
    {
        var map = await CreateTestMap();
        Entity<WGLiveScreenComponent> ipc = default;

        await Server.WaitAssertion(() =>
        {
            ipc = SpawnIpc(map, Own);
            Assert.That(SEntMan.System<WGLiveScreenSystem>().TryPick(ipc, Other), Is.True);
            Assert.That(SEntMan.System<WGChassisPanelSystem>().TryReboot(ipc, ipc), Is.True);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Face(ipc), Is.EqualTo("ScreenLoading"), "no loading face in a reboot."));

        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Face(ipc), Is.EqualTo(Other), "the picked face didn't come back after the reboot.");
            SetCharge(ipc, 0.1f);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Face(ipc), Is.EqualTo("ScreenExclaim"), "no warning at a tenth of the charge.");
            SetCharge(ipc, 1f);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Face(ipc), Is.EqualTo(Other), "the warning stayed after a recharge.");

            var chassis = SEntMan.GetComponent<WGChassisComponent>(ipc);
            var bay = SEntMan.System<WGChassisBaySystem>();
            bay.SetBay((ipc, chassis), true);
            var pump = SEntMan.System<SharedBodySystem>().GetBodyOrgans(ipc)
                .Single(organ => SEntMan.HasComponent<HeartComponent>(organ.Id)).Id;
            Assert.That(bay.TryPull((ipc, chassis), pump, ipc), Is.True);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Face(ipc), Is.EqualTo("ScreenBsod"), "no error screen on a chassis without its pump.");
            Assert.That(WornScreen(ipc), Is.EqualTo(Own));
        });
    }

    [Test]
    public async Task NeedsAScreenAndAnIpc()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var bare = SpawnIpc(map, null);
            Assert.That(SEntMan.System<WGLiveScreenSystem>().TryPick(bare, Other), Is.False, "a face on a head without a screen.");

            var profile = HumanoidCharacterProfile.RandomWithSpecies("Human").WithBiotype(WGBiotype.Synthetic);
            var human = SEntMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null, profile, station: null);
            Assert.That(SEntMan.HasComponent<WGLiveScreenComponent>(human), Is.False, "every synthetic body got a screen.");

            var flesh = HumanoidCharacterProfile.DefaultWithSpecies("IPC").WithBiotype(WGBiotype.Organic);
            var organic = SEntMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null, flesh, station: null);
            Assert.That(SEntMan.HasComponent<WGLiveScreenComponent>(organic), Is.False, "a body of flesh kept its screen.");
        });
    }

    /// <summary>Every face on the wheel, and every fault's, is a screen an IPC can wear.</summary>
    [Test]
    public async Task EveryFaceIsAScreen()
    {
        await Server.WaitAssertion(() =>
        {
            var faults = new WGLiveScreenComponent();
            var faces = SProtoMan.EnumeratePrototypes<WGIpcScreenGroupPrototype>().SelectMany(group => group.Screens).ToList();
            Assert.That(faces, Is.Unique);
            Assert.Multiple(() =>
            {
                foreach (var face in faces.Append(faults.LowChargeFace).Append(faults.RebootFace).Append(faults.ShutdownFace))
                {
                    Assert.That(SProtoMan.TryIndex(face, out var marking), Is.True, $"no marking {face}");
                    Assert.That(marking?.MarkingCategory, Is.EqualTo(MarkingCategories.HeadSide));
                    Assert.That(marking?.SpeciesRestrictions, Does.Contain("IPC"));
                }
            });
        });
    }

    private Entity<WGLiveScreenComponent> SpawnIpc(TestMapData map, string? screen)
    {
        var ipc = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
        if (screen != null)
            SEntMan.System<SharedHumanoidAppearanceSystem>().AddMarking(ipc, screen, Color.White, forced: true);
        return (ipc, SEntMan.GetComponent<WGLiveScreenComponent>(ipc));
    }

    private string? Face(Entity<WGLiveScreenComponent> ipc)
    {
        return SharedWGLiveScreenSystem.Shown(ipc.Comp!)?.Id;
    }

    private string WornScreen(EntityUid ipc)
    {
        return SEntMan.GetComponent<HumanoidAppearanceComponent>(ipc).MarkingSet.Markings[MarkingCategories.HeadSide].Single().MarkingId;
    }

    private void SetCharge(EntityUid ipc, float share)
    {
        Assert.That(SEntMan.System<WGChassisPanelSystem>().TryGetCell(ipc, out var cell));
        SEntMan.System<BatterySystem>().SetCharge(cell!.Value.Owner, cell.Value.Comp.MaxCharge * share, cell.Value.Comp);
    }
}

/// <summary>What a client draws on the screen.</summary>
[TestFixture]
[TestOf(typeof(Client._WG.RaceIpc.WGLiveScreenSystem))]
public sealed class LiveScreenDrawTest : WolfmedGameTest
{
    private const string Layer = "ScreenSmile-ipc_screen_smile";

    [Test]
    public async Task DrawsTheFaceOverTheMarking()
    {
        var map = await CreateTestMap();
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            ipc = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            SEntMan.System<SharedHumanoidAppearanceSystem>().AddMarking(ipc, "ScreenSmile", Color.White, forced: true);
        });
        await Pair.RunTicksSync(10);

        var net = SEntMan.GetNetEntity(ipc);
        Assert.That(await Drawn(net), Is.EqualTo("ipc_screen_smile"));

        await Server.WaitAssertion(() =>
        {
            var screen = SEntMan.GetComponent<WGLiveScreenComponent>(ipc);
            Assert.That(SEntMan.System<WGLiveScreenSystem>().TryPick((ipc, screen), "ScreenFrown"), Is.True);
        });
        await Pair.RunTicksSync(10);
        Assert.That(await Drawn(net), Is.EqualTo("ipc_screen_frown"));

        // Any other change to the character's looks rebuilds all its markings.
        await Server.WaitPost(() => SEntMan.System<SharedHumanoidAppearanceSystem>().AddMarking(ipc, "RobotAntennaTv", Color.White, forced: true));
        await Pair.RunTicksSync(10);
        Assert.That(await Drawn(net), Is.EqualTo("ipc_screen_frown"), "a rebuild of the markings put the old face back.");
    }

    /// <summary>A fault shows on a screen of any colour, and the owner's colour comes back after it.</summary>
    [Test]
    public async Task FaultShowsOnADarkScreen()
    {
        var map = await CreateTestMap();
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            ipc = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            SEntMan.System<SharedHumanoidAppearanceSystem>().AddMarking(ipc, "ScreenSmile", Color.Black, forced: true);
        });
        await Pair.RunTicksSync(10);

        var net = SEntMan.GetNetEntity(ipc);
        Assert.That(await Tint(net), Is.EqualTo(Color.Black));

        await SetCharge(ipc, 0.1f);
        Assert.That(await Drawn(net), Is.EqualTo("ipc_screen_exclaim"));
        Assert.That((await Tint(net)).G, Is.GreaterThan(0.4f), "the warning can't be seen.");

        await SetCharge(ipc, 1f);
        Assert.That(await Tint(net), Is.EqualTo(Color.Black), "the screen kept the warning's colour.");
    }

    private async Task SetCharge(EntityUid ipc, float share)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WGChassisPanelSystem>().TryGetCell(ipc, out var cell));
            SEntMan.System<BatterySystem>().SetCharge(cell!.Value.Owner, cell.Value.Comp.MaxCharge * share, cell.Value.Comp);
        });
        await RunSeconds(1);
        await Pair.RunTicksSync(10);
    }

    private async Task<Color> Tint(NetEntity net)
    {
        var tint = Color.White;
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(net, out var uid), Is.True, "the client doesn't have the IPC.");
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid!.Value);
            Assert.That(CEntMan.System<SpriteSystem>().LayerMapTryGet((uid.Value, sprite), Layer, out var index, false), Is.True);
            tint = sprite[index].Color;
        });
        return tint;
    }

    private async Task<string?> Drawn(NetEntity net)
    {
        string? state = null;
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(net, out var uid), Is.True, "the client doesn't have the IPC.");
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid!.Value);
            var sprites = CEntMan.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((uid.Value, sprite), Layer, out var index, false), Is.True, "the screen has no layer.");
            state = sprites.LayerGetRsiState((uid.Value, sprite), index).Name;
        });
        return state;
    }
}
