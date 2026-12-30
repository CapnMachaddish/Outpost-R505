#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.RaceProtogen;
using Content.Client.Lobby;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceIpc;
using Content.Server._WG.Synthetics;
using Content.Server.Chat.Systems;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ClientScreenSystem = Content.Client._WG.RaceIpc.WGLiveScreenSystem;
using ServerVisorSystem = Content.Server._WG.RaceProtogen.Visor.WGProtogenVisorSystem;

namespace Content.IntegrationTests.Tests._WG.RaceProtogen;

/// <summary>The screen of an IPC and the visor of a Synth: there once the player makes one, and like before until then.</summary>
[TestFixture]
[TestOf(typeof(WGVisorHeads))]
public sealed class MachineVisorTest : WolfmedGameTest
{
    private const string Happy = "WGVisorHappy";
    private const string Smile = "ScreenSmile";
    private const string Frown = "ScreenFrown";
    private const string BareHead = "CyberLimbsMarkingMorpheusHeadAlt";

    private static readonly ProtoId<SpeciesPrototype> Ipc = "IPC";
    private static readonly ProtoId<WGVisorMoodPrototype> LowCharge = "WGVisorLowCharge";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    /// <summary>Every monitor head can be worn and shows every face, and every screen marking makes room for the player's own.</summary>
    [Test]
    public async Task EveryHeadShowsEveryFace()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var ipc = VisorOf(prototypes, Ipc);
            Assert.That(ipc.Heads, Has.Count.EqualTo(7));
            Assert.That(ipc.Heads.ContainsKey(BareHead), Is.False);
            Assert.Multiple(() =>
            {
                foreach (var marking in ipc.Heads.Keys)
                {
                    Assert.That(prototypes.Index(marking).BodyPart, Is.EqualTo(HumanoidVisualLayers.Head), marking.Id);
                    Assert.That(prototypes.Index(marking).SpeciesRestrictions, Does.Contain("IPC"), marking.Id);
                }

                foreach (var screen in prototypes.EnumeratePrototypes<WGIpcScreenGroupPrototype>().SelectMany(group => group.Screens))
                {
                    Assert.That(WGVisorHeads.Replaces(ipc, screen), $"{screen} stays under a screen the player made.");
                }
            });

            // Those of a synthetic body of every other species too.
            foreach (var species in prototypes.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart && species.ID != "Protogen"))
            {
                var visor = VisorOf(prototypes, species.ID, WGBiotype.Synthetic);
                Assert.That(visor.Optional, Is.True, species.ID);
                var design = WGVisorCode.Read(visor.Start, prototypes);
                Assert.That(design, Is.Not.Null, "it can't be started with.");
                // Others take their light from the face.
                design!.Material = WGVisorMaterial.Glass;
                var heads = visor.Heads.Count > 0 ? visor.Heads.Values.ToList() : new List<ProtoId<WGVisorHeadPrototype>> { visor.Head!.Value };
                foreach (var head in heads)
                {
                    var screen = WGVisorScreen.OnHead(design, prototypes.Index(head), prototypes.Index<WGVisorOutlinePrototype>(design.Outline));
                    foreach (var mood in prototypes.EnumeratePrototypes<WGVisorMoodPrototype>())
                    {
                        var face = WGVisorRaster.Draw(design, mood, screen, prototypes, true);
                        var none = Without(design, mood, prototypes);
                        var blank = WGVisorRaster.Draw(none, mood, screen, prototypes, true);
                        foreach (var facing in new[] { WGVisorScreen.South, WGVisorScreen.East, WGVisorScreen.West })
                        {
                            Assert.That(Differences(face, blank, facing), Is.GreaterThan(0), $"{mood.ID} doesn't show on {head}, facing {facing}.");
                        }
                    }
                }
            }
        });
    }

    /// <summary>A character from before looks as it did, reacts to nothing and has no more to press.</summary>
    [Test]
    public async Task WithoutOneNothingChanges([Values("IPC", "Synth")] string species)
    {
        var map = await CreateTestMap();
        EntityUid body = default;
        await Server.WaitPost(() => body = Spawn(map, species, string.Empty, species == "IPC" ? Smile : null));
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var visor = SEntMan.GetComponent<WGProtogenVisorComponent>(body);
            Assert.That(visor.ActionEntity, Is.Null, "it got an action for a visor it doesn't have.");
            Assert.That(SEntMan.System<ServerVisorSystem>().TryHold((body, visor), Happy), Is.False);
            SEntMan.System<ChatSystem>().TryEmoteWithoutChat(body, "Laugh");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<WGProtogenVisorComponent>(body).Shown, Is.Null));

        var layer = species == "IPC" ? "ScreenSmile-ipc_screen_smile" : "SynthVisor-visor";
        Assert.That(await Look(body, layer), Is.EqualTo((true, false, false)), "the marking isn't what it was.");
    }

    [Test]
    public async Task ASynthTurnsItOnAndOff()
    {
        var map = await CreateTestMap();
        const string marking = "SynthVisor-visor_plate";
        EntityUid synth = default;
        await Server.WaitPost(() => synth = Spawn(map, "Synth", Start("Synth")));
        await RunSeconds(1);
        Assert.That(await Look(synth, marking), Is.EqualTo((false, true, false)), "it didn't take the place of the marking.");

        await Server.WaitAssertion(() =>
        {
            var visor = SEntMan.GetComponent<WGProtogenVisorComponent>(synth);
            Assert.That(visor.ActionEntity, Is.Not.Null, "there is no wheel of moods.");
            Assert.That(SEntMan.System<ServerVisorSystem>().TryHold((synth, visor), Happy), Is.True);
            Assert.That(visor.Shown?.Id, Is.EqualTo(Happy));
            var mask = SEntMan.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(synth, mask, "mask", silent: true, force: true), Is.True);
        });
        await RunSeconds(1.5f);
        Assert.That((await Look(synth, marking)).Own, Is.False, "it shows through a gas mask.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WGProtogenVisorComponent>(synth).Shown, Is.Null, "a mood was sent through a gas mask.");
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(synth, "mask", silent: true, force: true), Is.True);
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(synth, Profile("Synth", string.Empty, null));
        });
        await RunSeconds(1.5f);
        Assert.That(await Look(synth, marking), Is.EqualTo((true, false, false)), "the marking didn't come back.");
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<WGProtogenVisorComponent>(synth).ActionEntity, Is.Null, "the wheel stayed."));
    }

    /// <summary>A character is dressed before its looks are loaded, so a helmet that was there first has to hide the visor too.</summary>
    [Test]
    public async Task AHelmetWornFromTheStartHidesIt([Values("IPC", "Synth")] string species)
    {
        var map = await CreateTestMap();
        EntityUid body = default;
        await Server.WaitAssertion(() =>
        {
            body = Spawn(map, species, string.Empty);
            var helmet = SEntMan.SpawnAttachedTo("ClothingHeadHelmetEVA", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(body, helmet, "head", silent: true, force: true), Is.True);
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(body, Profile(species, Start(species), null));
        });
        await RunSeconds(1.5f);
        Assert.That((await Look(body, null)).Own, Is.False, "it shows through the helmet.");
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<InventorySystem>().TryUnequip(body, "head", silent: true, force: true), Is.True));
        await RunSeconds(1.5f);
        Assert.That((await Look(body, null)).Own, Is.True, "it didn't come back.");
    }

    /// <summary>Moods and pictures make room for each other, and what is wrong with the chassis goes over both.</summary>
    [Test]
    public async Task AFaultGoesOverAMoodAndAPicture()
    {
        var map = await CreateTestMap();
        const string marking = "ScreenSmile-ipc_screen_smile";
        EntityUid ipc = default;
        await Server.WaitPost(() => ipc = Spawn(map, "IPC", Start("IPC"), Smile));
        await RunSeconds(1);
        Assert.That(await Look(ipc, marking), Is.EqualTo((false, true, false)), "it didn't take the place of the marking.");

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WGProtogenVisorComponent>(ipc).ActionEntity, Is.Null, "there are two wheels.");
            Assert.That(Hold(ipc, LowCharge), Is.False, "a fault can be faked.");
            Assert.That(Hold(ipc, Happy), Is.True);
            Assert.That(Pick(ipc, Frown), Is.False, "a mood and a picture in a row.");
            SetCharge(ipc, 0.1f);
        });
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shown(ipc), Is.EqualTo(LowCharge.Id), "no warning over a mood.");
            SEntMan.System<ChatSystem>().TryEmoteWithoutChat(ipc, "Laugh");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shown(ipc), Is.EqualTo(LowCharge.Id), "a laugh went over the warning.");
            SetCharge(ipc, 1f);
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shown(ipc), Is.EqualTo(Happy), "the mood didn't come back.");
            Assert.That(Pick(ipc, Frown), Is.True);
            Assert.That(Hold(ipc, Happy), Is.False, "a picture and a mood in a row.");
        });
        await RunSeconds(1);
        Assert.That(await Look(ipc, marking), Is.EqualTo((false, false, true)), "the picture isn't up.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shown(ipc), Is.Null);
            SetCharge(ipc, 0.1f);
        });
        await RunSeconds(1.5f);
        Assert.That(await Look(ipc, marking), Is.EqualTo((false, true, false)), "no warning over a picture.");
        await Server.WaitPost(() => SetCharge(ipc, 1f));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hold(ipc, Happy), Is.True);
            Assert.That(SEntMan.GetComponent<WGLiveScreenComponent>(ipc).Face, Is.Null, "the picture stayed under the mood.");
        });
        await RunSeconds(3.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Pick(ipc, null), Is.True, "the wheel can't let go of a mood.");
            Assert.That(Shown(ipc), Is.Null);
        });
    }

    /// <summary>A helmet and a head without a monitor show nothing. A gas mask leaves the glass in sight, as it did.</summary>
    [Test]
    public async Task ACoveredOrMissingScreenShowsNothing()
    {
        var map = await CreateTestMap();
        EntityUid ipc = default, bare = default;
        await Server.WaitAssertion(() =>
        {
            ipc = Spawn(map, "IPC", Start("IPC"));
            Assert.That(Hold(ipc, Happy), Is.True);
            var mask = SEntMan.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);
            SEntMan.System<InventorySystem>().TryEquip(ipc, mask, "mask", silent: true, force: true);

            var profile = HumanoidCharacterProfile.DefaultWithSpecies("IPC").WithVisor(Start("IPC"));
            var markings = profile.Appearance.Markings.Where(marking => marking.MarkingId != "MobIPCHeadDefault").ToList();
            markings.Add(new Marking(BareHead, 1));
            bare = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(bare, profile.WithCharacterAppearance(profile.Appearance.WithMarkings(markings)));
            Assert.That(Hold(bare, Happy), Is.False, "a mood on a head without a screen.");
        });
        await RunSeconds(1.5f);
        Assert.That((await Look(ipc, null)).Own, Is.True, "a gas mask hides the glass.");
        Assert.That((await Look(bare, null)).Own, Is.False, "a screen on a head without one.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shown(ipc), Is.EqualTo(Happy));
            Assert.That(Shown(bare), Is.Null);
            var helmet = SEntMan.SpawnAttachedTo("ClothingHeadHelmetEVA", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(ipc, helmet, "head", silent: true, force: true), Is.True);
        });
        await RunSeconds(1.5f);
        Assert.That((await Look(ipc, null)).Own, Is.False, "it shows through a helmet.");
        await Server.WaitAssertion(() => Assert.That(Shown(ipc), Is.Null));
    }

    /// <summary>
    /// The wheel has moods where there is a screen to hold them on, and pictures for the species' own head. A custom body
    /// without a screen has neither.
    /// </summary>
    [Test]
    public async Task TheWheelOffersOnlyWhatShows()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var start = WGVisorCode.Clean(VisorOf(prototypes, Ipc).Start, prototypes);
            Assert.That(Offered(Doll(Profile("IPC", start, null))), Is.EqualTo((true, true)));
            Assert.That(Offered(Doll(Profile("IPC", string.Empty, Smile))), Is.EqualTo((false, true)), "moods without a screen made for them.");
            Assert.That(Offered(Doll(Profile("IPC", start, BareHead))), Is.EqualTo((false, true)), "moods on a head without a screen.");

            var bodies = CEntMan.System<ClientBodyRigSystem>();
            var doll = Doll(Profile("IPC", start, null));
            var rig = bodies.Template("IPC", CEntMan.GetComponent<HumanoidAppearanceComponent>(doll).Sex, doll)!.Clone();
            CEntMan.DeleteEntity(doll);
            var bare = rig.Clone();
            WGVisorParts.Set(bare, 0, false);
            foreach (var (body, moods) in new[] { (rig, true), (bare, false) })
            {
                doll = Doll(Profile("IPC", start, null));
                var key = bodies.RegisterLocal(body);
                CEntMan.GetComponent<HumanoidAppearanceComponent>(doll).BodyRig = key;
                bodies.Refresh(doll);
                Assert.That(bodies.IsWorn(doll), Is.True, "the doll doesn't wear the body.");
                Assert.That(Offered(doll), Is.EqualTo((moods, false)), "on a custom body.");
                bodies.ForgetLocal(key);
            }
        });

        (bool Moods, bool Pictures) Offered(EntityUid doll)
        {
            var (moods, groups) = CEntMan.System<ClientScreenSystem>().Offered(doll);
            CEntMan.DeleteEntity(doll);
            return (moods.Count > 0, groups.Count > 0);
        }
    }

    /// <summary>A wheel opens where the mouse is, and beside the body when it would lie over that.</summary>
    [Test]
    public void TheWheelLeavesTheFaceInSight()
    {
        const float reach = 60f, radius = 225f;
        var screen = new Vector2(1280, 720);
        var middle = screen / 2f;
        Assert.That(WGProtogenVisorSystem.Beside(new Vector2(1000, 400), middle, reach, radius, screen), Is.EqualTo(new Vector2(1000, 400)));
        foreach (var (mouse, body) in new[]
                 {
                     (middle, middle),
                     (middle - new Vector2(50, 0), middle),
                     (new Vector2(30, 360), new Vector2(300, 360)),
                     (new Vector2(1250, 40), new Vector2(1100, 100)),
                 })
        {
            var at = WGProtogenVisorSystem.Beside(mouse, body, reach, radius, screen);
            Assert.That(MathF.Abs(at.X - body.X), Is.GreaterThanOrEqualTo(reach + radius), $"from {mouse} it covers a body at {body}.");
            Assert.That(at.X, Is.InRange(radius, screen.X - radius));
            Assert.That(at.Y, Is.InRange(radius, screen.Y - radius));
        }

        Assert.That(WGProtogenVisorSystem.Beside(middle - new Vector2(50, 0), middle, reach, radius, screen).X, Is.LessThan(middle.X), "it opens on the far side.");
    }

    /// <summary>An IPC of flesh keeps the look its player made, and gets the plain wheel of moods.</summary>
    [Test]
    public async Task FleshHoldsMoodsWithoutAChassis()
    {
        var map = await CreateTestMap();
        EntityUid body = default;
        HumanoidCharacterProfile profile = default!;
        await Server.WaitPost(() =>
        {
            profile = HumanoidCharacterProfile.DefaultWithSpecies("IPC").WithVisor(Start("IPC")).WithBiotype(WGBiotype.Organic);
            body = SEntMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null, profile, station: null);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGLiveScreenComponent>(body), Is.False);
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(body).Visor, Is.EqualTo(profile.Visor));
            Assert.That(SEntMan.GetComponent<WGProtogenVisorComponent>(body).ActionEntity, Is.Not.Null, "there is no wheel left.");
        });
    }

    [Test]
    public async Task ASeveredHeadKeepsIt([Values("IPC", "Synth")] string species)
    {
        var map = await CreateTestMap();
        EntityUid head = default;
        await Server.WaitAssertion(() =>
        {
            var body = Spawn(map, species, Start(species));
            head = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Head).First().Id;
            Assert.That(SEntMan.System<WolfmedBodySystem>().TryDetachPart(head), Is.True);
            Assert.That(SEntMan.GetComponent<WGSeveredVisorComponent>(head).Visor, Is.EqualTo(Start(species)));
        });
        await RunSeconds(1);
        Assert.That((await Look(head, null)).Own, Is.True, "the head shows no visor of its player's.");
    }

    /// <summary>
    /// A custom body gets the screen it had as a part. Its own art reports a fault, and a face shows once the player made one.
    /// </summary>
    [Test]
    public async Task ACustomBodyHasItToo([Values("IPC", "Synth")] string species)
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var bodies = CEntMan.System<ClientBodyRigSystem>();
            var profile = Profile(species, string.Empty, species == "IPC" ? Smile : null);
            var doll = Doll(profile);
            var humanoid = CEntMan.GetComponent<HumanoidAppearanceComponent>(doll);
            var rig = bodies.Template(species, humanoid.Sex, doll)!.Clone();
            Assert.That(WGVisorParts.Find(rig), Is.GreaterThanOrEqualTo(0), "the screen is gone.");
            CEntMan.DeleteEntity(doll);

            doll = Doll(profile);
            humanoid = CEntMan.GetComponent<HumanoidAppearanceComponent>(doll);
            var key = bodies.RegisterLocal(rig);
            humanoid.BodyRig = key;
            bodies.Refresh(doll);
            Assert.That(ShowsOnBody(doll), Is.False, "the part isn't drawn as it is.");
            var visors = CEntMan.System<WGProtogenVisorSystem>();
            if (species == "IPC")
            {
                visors.Preview(doll, LowCharge);
                Assert.That(ShowsOnBody(doll), Is.True, "no warning on the part.");
            }

            humanoid.Visor = WGVisorCode.Clean(VisorOf(prototypes, species).Start, prototypes);
            visors.Preview(doll, null);
            Assert.That(ShowsOnBody(doll), Is.True, "no face on the part.");
            CEntMan.DeleteEntity(doll);
            bodies.ForgetLocal(key);
        });
    }

    private static WGProtogenVisorComponent VisorOf(IPrototypeManager prototypes, ProtoId<SpeciesPrototype> species, WGBiotype biotype = WGBiotype.Default)
    {
        var visor = WGVisorCode.VisorOf(species, prototypes, IoCManager.Resolve<IComponentFactory>(), biotype);
        Assert.That(visor, Is.Not.Null, $"{species} has none.");
        return visor!;
    }

    /// <summary>The line of the visor a player of a species starts with.</summary>
    private string Start(string species)
    {
        return WGVisorCode.Clean(VisorOf(SProtoMan, species).Start, SProtoMan);
    }

    private static HumanoidCharacterProfile Profile(string species, string code, string? marking)
    {
        // With the markings a new character of the species has.
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species)
            .WithCharacterAppearance(HumanoidCharacterAppearance.DefaultWithSpecies(species))
            .WithVisor(code);
        return marking == null
            ? profile
            : profile.WithCharacterAppearance(profile.Appearance.WithMarkings(profile.Appearance.Markings.Append(new Marking(marking, 1)).ToList()));
    }

    private EntityUid Spawn(TestMapData map, string species, string code, string? marking = null)
    {
        var body = SEntMan.SpawnAttachedTo(SProtoMan.Index<SpeciesPrototype>(species).Prototype, map.GridCoords);
        SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(body, Profile(species, code, marking));
        return body;
    }

    private EntityUid Doll(HumanoidCharacterProfile profile)
    {
        var lobby = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
        return lobby.LoadProfileEntity(profile, null, false);
    }

    private bool Hold(EntityUid uid, string? mood)
    {
        return SEntMan.System<ServerVisorSystem>().TryHold((uid, SEntMan.GetComponent<WGProtogenVisorComponent>(uid)), mood);
    }

    private bool Pick(EntityUid uid, string? face)
    {
        return SEntMan.System<WGLiveScreenSystem>().TryPick((uid, SEntMan.GetComponent<WGLiveScreenComponent>(uid)), face);
    }

    private string? Shown(EntityUid uid)
    {
        return SEntMan.GetComponent<WGProtogenVisorComponent>(uid).Shown?.Id;
    }

    private void SetCharge(EntityUid ipc, float share)
    {
        Assert.That(SEntMan.System<WGChassisPanelSystem>().TryGetCell(ipc, out var cell));
        SEntMan.System<BatterySystem>().SetCharge(cell!.Value.Owner, cell.Value.Comp.MaxCharge * share, cell.Value.Comp);
    }

    /// <summary>What a client draws on a head: a marking, what its player made, and a picture.</summary>
    private async Task<(bool Marking, bool Own, bool Picture)> Look(EntityUid server, string? marking)
    {
        var net = SEntMan.GetNetEntity(server);
        var look = (false, false, false);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(net, out var uid), Is.True, "the client doesn't have the body.");
            look = (marking != null && Visible(uid!.Value, marking),
                Visible(uid!.Value, WGProtogenVisorSystem.GlowLayer),
                Visible(uid.Value, WGProtogenVisorSystem.PictureLayer));
        });
        return look;
    }

    private bool ShowsOnBody(EntityUid uid)
    {
        return WGProtogenVisorSystem.BodyLayers.Any(layers => Visible(uid, layers.Lit) || Visible(uid, layers.Glow));
    }

    private bool Visible(EntityUid uid, string key)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
        return CEntMan.System<SpriteSystem>().TryGetLayer((uid, sprite), key, out var layer, false) && layer.Visible;
    }

    /// <summary>The same visor with nothing on its screen in a mood.</summary>
    private static WGVisorDesign Without(WGVisorDesign design, WGVisorMoodPrototype mood, IPrototypeManager prototypes)
    {
        var none = WGVisorCode.Read(WGVisorCode.Write(design, prototypes), prototypes)!;
        none.Faces[mood.ID] = new WGVisorFace { Screen = design.FaceOf(mood, prototypes).Screen };
        return none;
    }

    private static int Differences(WGVisorPicture one, WGVisorPicture two, int facing)
    {
        var count = 0;
        for (var y = 0; y < one.Size; y++)
        {
            for (var x = 0; x < one.Size; x++)
            {
                var index = BodyRigRules.PixelIndex(one.Size, facing, x, y);
                if (Enumerable.Range(index, 4).Any(i => one.Lit[0][i] != two.Lit[0][i] || one.Glow[0][i] != two.Glow[0][i]))
                    count++;
            }
        }

        return count;
    }
}
