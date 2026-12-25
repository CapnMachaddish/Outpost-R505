#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CharacterStudio;
using Content.Client._WG.RaceProtogen;
using Content.Client.Lobby;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Database;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;
using ServerVisorSystem = Content.Server._WG.RaceProtogen.Visor.WGProtogenVisorSystem;

namespace Content.IntegrationTests.Tests._WG.RaceProtogen;

/// <summary>The visor of a custom body: a part its player draws, with the faces inside its outline.</summary>
[TestFixture]
[TestOf(typeof(WGVisorParts))]
public sealed class VisorBodyTest : WolfmedGameTest
{
    private const string Happy = "WGVisorHappy";
    private const int South = 0, North = 1, East = 2, West = 3;

    private static readonly ProtoId<WGVisorHeadPrototype> Head = "WGVisorHeadProtogen";
    private static readonly ProtoId<WGVisorOutlinePrototype> Wedge = "WGVisorOutlineWedge";
    private static readonly ProtoId<WGVisorMoodPrototype> HappyMood = Happy;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    /// <summary>Made custom, a Protogen has the visor it had, in its place, whether it is a marking or the player's own.</summary>
    [Test]
    public async Task GoingCustomKeepsTheVisor([Values] bool own)
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var design = new WGVisorDesign { Outline = Wedge.Id, Width = 110 };
            var rig = Template(own ? WGVisorCode.Write(design, prototypes) : string.Empty);
            var part = WGVisorParts.Find(rig);
            Assert.That(part, Is.GreaterThanOrEqualTo(0), "the visor is gone.");
            Assert.Multiple(() =>
            {
                Assert.That(rig.Parts.Count(other => other.Visor), Is.EqualTo(1));
                Assert.That(rig.Parts[rig.Parts[part].Parent].Kind, Is.EqualTo(BodyRigKind.Head));
                Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);
            });

            if (!own)
                return;

            var screen = WGVisorScreen.OnHead(design, prototypes.Index(Head), prototypes.Index(Wedge));
            foreach (var side in screen.Sides)
            {
                // The head's square starts 8 pixels right of the human frame.
                var drawn = StudioBody.Bounds(rig.Parts[part].Pixels, rig.Canvas, side.Facing)!.Value;
                var left = side.Points.Min(point => point.X) / 2 + 8 + rig.FrameX;
                var right = side.Points.Max(point => point.X) / 2 + 9 + rig.FrameX;
                var top = side.Points.Min(point => point.Y) / 2 + rig.FrameY;
                var bottom = side.Points.Max(point => point.Y) / 2 + 1 + rig.FrameY;
                Assert.Multiple(() =>
                {
                    Assert.That(drawn.Left, Is.EqualTo(left).Within(1), $"facing {side.Facing}");
                    Assert.That(drawn.Right, Is.EqualTo(right).Within(1), $"facing {side.Facing}");
                    Assert.That(drawn.Top, Is.EqualTo(top).Within(1), $"facing {side.Facing}");
                    Assert.That(drawn.Bottom, Is.EqualTo(bottom).Within(1), $"facing {side.Facing}");
                });
            }
        });
    }

    /// <summary>Whatever is drawn is the screen: every face is inside it on each side, and under what lies over it.</summary>
    [Test]
    public async Task TheFaceStaysInTheOutline()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var rig = Template(string.Empty);
            var part = WGVisorParts.Find(rig);
            var sheet = new byte[BodyRigRules.SheetBytes(rig.Canvas)];
            // An L from the front, far from the head, a sliver from the east, nothing from the west and a block at the back.
            Fill(sheet, rig.Canvas, South, new UIBox2i(2, 14, 8, 30));
            Fill(sheet, rig.Canvas, South, new UIBox2i(2, 24, 22, 30));
            Fill(sheet, rig.Canvas, East, new UIBox2i(20, 14, 23, 30));
            Fill(sheet, rig.Canvas, North, new UIBox2i(10, 14, 20, 20));
            rig.Parts[part].Pixels = sheet;
            // Over the arms and all else it lies on now.
            Array.Fill(rig.Parts[part].Order, 254);

            var cover = new BodyRigPart { Name = "cover", Parent = 0, Pixels = new byte[sheet.Length] };
            Fill(cover.Pixels, rig.Canvas, South, new UIBox2i(2, 24, 6, 30));
            Array.Fill(cover.Order, 255);
            rig.Parts.Add(cover);

            var showing = BodyRigRules.Showing(rig, BodyRigRules.AllPresent(rig));
            var cut = WGVisorCut.Of(rig, showing, null, true)!;
            foreach (var mood in WGVisorCode.Moods(prototypes))
            {
                var design = new WGVisorDesign { Glow = false };
                var picture = WGVisorRaster.Draw(design, mood, cut.Screen, prototypes, false);
                for (var frame = 0; frame < picture.Delays.Count; frame++)
                {
                    for (var f = 0; f < BodyRigRules.Facings; f++)
                    {
                        CheckInside(rig, part, cover, cut, picture, frame, f, mood.ID);
                    }
                }
            }

            var happy = WGVisorRaster.Draw(new WGVisorDesign(), prototypes.Index(HappyMood), cut.Screen, prototypes, true);
            Assert.That(Lit(happy, happy.Glow[0], South), Is.GreaterThan(0), "there is no face in front.");
            Assert.That(Lit(happy, happy.Glow[0], North), Is.Zero, "there is a face at the back.");
            Assert.That(Lit(happy, happy.Lit[0], North), Is.GreaterThan(0), "the screen at the back is missing.");
            Assert.That(Lit(happy, happy.Lit[0], West) + Lit(happy, happy.Glow[0], West), Is.Zero);

            // Gone with the part it is on.
            var head = rig.Parts[part].Parent;
            Assert.That(WGVisorCut.Of(rig, BodyRigRules.Showing(rig, ~(1UL << head)), null, true), Is.Null);
        });
    }

    [Test]
    public async Task MoodsShowOnACustomBody()
    {
        var map = await CreateTestMap();
        BodyRigData rig = default!;
        await Client.WaitPost(() => rig = Template(string.Empty));
        // Its hash has to be one no other test has.
        rig.Parts[0].Name = Guid.NewGuid().ToString("N")[..8];
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);
        var hash = ServerBodyRigSystem.Hash(rig);
        var db = Server.ResolveDependency<IServerDbManager>();
        Assert.That((await db.SaveBodyRigAsync(Guid.NewGuid(), 0, "visor", hash, BodyRigCodec.Encode(rig, false), 8)).Error, Is.Null);

        EntityUid protogen = default;
        await Server.WaitPost(() =>
        {
            protogen = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Protogen")
                .WithBodyRig(hash)
                .WithVisor(WGVisorCode.Write(new WGVisorDesign(), SProtoMan));
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(protogen, profile);
        });
        await PoolManager.WaitUntil(Server, () => SEntMan.System<ServerBodyRigSystem>().IsFitted(protogen), maxTicks: 600);
        var net = SEntMan.GetNetEntity(protogen);
        for (var i = 0; i < 120 && !IsWorn(net); i++)
        {
            await Pair.RunTicksSync(5);
        }

        await RunSeconds(1);

        var rest = await Look(net);
        Assert.That((rest.OnBody, rest.OnHead), Is.EqualTo((true, false)), "the visor isn't on the custom body.");

        await Server.WaitAssertion(() =>
        {
            var visor = SEntMan.GetComponent<WGProtogenVisorComponent>(protogen);
            Assert.That(SEntMan.System<ServerVisorSystem>().TryHold((protogen, visor), Happy), Is.True);
        });
        await RunSeconds(1);
        var happy = await Look(net);
        Assert.That(happy.OnBody, Is.True);
        Assert.That(happy.Rsi, Is.Not.Null.And.Not.SameAs(rest.Rsi), "the mood didn't reach the custom body.");

        await Server.WaitAssertion(() =>
        {
            var helmet = SEntMan.SpawnAttachedTo("ClothingHeadHelmetEVA", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(protogen, helmet, "head", silent: true, force: true), Is.True);
        });
        await RunSeconds(1.5f);
        Assert.That((await Look(net)).OnBody, Is.False, "it shows through a helmet.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WGProtogenVisorComponent>(protogen).Shown, Is.Null, "a mood was sent through a helmet.");
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(protogen, "head", silent: true, force: true), Is.True);
        });
        await RunSeconds(1.5f);
        Assert.That((await Look(net)).OnBody, Is.True, "it didn't come back.");

        // The part is lost, and the face with it. Then the body is taken off, and the plain visor is back.
        await Server.WaitAssertion(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(protogen);
            humanoid.BodyRigPresent = ~(1UL << rig.Parts[WGVisorParts.Find(rig)].Parent);
            SEntMan.Dirty(protogen, humanoid);
            Assert.That(SEntMan.System<ServerVisorSystem>().IsVisible(protogen), Is.False);
        });
        await RunSeconds(1);
        var lost = await Look(net);
        Assert.That((lost.OnBody, lost.OnHead), Is.EqualTo((false, false)), "the face stayed without its part.");

        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(protogen);
            humanoid.BodyRig = null;
            humanoid.BodyRigPresent = ulong.MaxValue;
            SEntMan.Dirty(protogen, humanoid);
        });
        await RunSeconds(1);
        var plain = await Look(net);
        Assert.That((plain.OnBody, plain.OnHead), Is.EqualTo((false, true)), "the plain visor didn't come back.");
    }

    /// <summary>Another species shows the part as it is drawn, and a Protogen's body without a visor shows none.</summary>
    [Test]
    public async Task OnlyAProtogenAndOnlyAVisorShowsAFace()
    {
        await Client.WaitAssertion(() =>
        {
            var bodies = CEntMan.System<ClientBodyRigSystem>();
            var code = WGVisorCode.Write(new WGVisorDesign(), Client.ResolveDependency<IPrototypeManager>());
            var rig = Template(string.Empty);
            var bare = rig.Clone();
            WGVisorParts.Set(bare, 0, false);
            foreach (var (species, body, shown) in new[] { ("Protogen", rig, true), ("Human", rig, false), ("Protogen", bare, false) })
            {
                var doll = Doll(species, code);
                var key = bodies.RegisterLocal(body);
                var humanoid = CEntMan.GetComponent<HumanoidAppearanceComponent>(doll);
                humanoid.Visor = code;
                humanoid.BodyRig = key;
                bodies.Refresh(doll);
                var look = LookOf(doll);
                Assert.That(bodies.IsWorn(doll), Is.True, "the doll doesn't wear the body.");
                Assert.That((look.OnBody, look.OnHead), Is.EqualTo((shown, false)), $"{species}, a visor: {body == rig}");
                CEntMan.DeleteEntity(doll);
                bodies.ForgetLocal(key);
            }
        });
    }

    /// <summary>
    /// A visor drawn behind the body from one side and in front of it from another is there from each side at once, and turning
    /// adds no layer, which would mix up those that a copy of the body goes by.
    /// </summary>
    [Test]
    public async Task ItStaysWhileTheBodyTurns()
    {
        await Client.WaitAssertion(() =>
        {
            var bodies = CEntMan.System<ClientBodyRigSystem>();
            var rig = Template(string.Empty);
            rig.Parts[WGVisorParts.Find(rig)].Depth = new[] { BodyRigDepth.Body, BodyRigDepth.Body, BodyRigDepth.Front, BodyRigDepth.Behind };
            var code = WGVisorCode.Write(new WGVisorDesign(), Client.ResolveDependency<IPrototypeManager>());
            var doll = Doll("Protogen", code);
            var humanoid = CEntMan.GetComponent<HumanoidAppearanceComponent>(doll);
            var key = bodies.RegisterLocal(rig);
            humanoid.BodyRig = key;
            // Put on while nothing of the visor shows.
            humanoid.HiddenLayers[HumanoidVisualLayers.Snout] = SlotFlags.HEAD;
            bodies.Refresh(doll);
            Assert.That(LookOf(doll).OnBody, Is.False);
            humanoid.HiddenLayers.Clear();
            CEntMan.System<WGProtogenVisorSystem>().Preview(doll, null);

            var count = CEntMan.GetComponent<SpriteComponent>(doll).AllLayers.Count();
            foreach (var (direction, depth) in new[] { (RsiDirection.East, BodyRigDepth.Front), (RsiDirection.West, BodyRigDepth.Behind), (RsiDirection.South, BodyRigDepth.Body) })
            {
                bodies.Turn(doll, direction);
                Assert.That(ShownDepths(doll), Is.EqualTo(new[] { depth }), $"facing {direction}");
            }

            Assert.That(CEntMan.GetComponent<SpriteComponent>(doll).AllLayers.Count(), Is.EqualTo(count));
            CEntMan.DeleteEntity(doll);
            bodies.ForgetLocal(key);
        });
    }

    /// <summary>A head that comes off a body of the species' own keeps the visor its player made, dark.</summary>
    [Test]
    public async Task ASeveredHeadKeepsTheVisor()
    {
        var map = await CreateTestMap();
        EntityUid head = default;
        await Server.WaitAssertion(() =>
        {
            var protogen = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Protogen").WithVisor(WGVisorCode.Write(new WGVisorDesign(), SProtoMan));
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(protogen, profile);
            head = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(protogen, BodyPartType.Head).First().Id;
            Assert.That(SEntMan.System<WolfmedBodySystem>().TryDetachPart(head), Is.True);
            Assert.That(SEntMan.GetComponent<WGSeveredVisorComponent>(head).Visor, Is.EqualTo(profile.Visor));
        });
        await RunSeconds(1);

        var net = SEntMan.GetNetEntity(head);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(net, out var uid), Is.True, "the client doesn't have the head.");
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid!.Value);
            Assert.That(LookOf(uid.Value).OnHead, Is.True, "the head shows no visor of its player's.");
            if (sprites.TryGetLayer((uid.Value, sprite), "ProtogenVisor-visor_protogen", out var marking, false))
                Assert.That(marking.Visible, Is.False, "the old visor marking is under it.");
        });
    }

    [Test]
    public async Task ABodyHasOneVisorAndItIsADecoration()
    {
        await Client.WaitAssertion(() =>
        {
            var rig = Template(string.Empty);
            var part = WGVisorParts.Find(rig);
            Assert.That(BodyRigCodec.Encode(rig, false)[4], Is.EqualTo(12));
            var read = BodyRigCodec.Decode(BodyRigCodec.Encode(rig, true), BodyRigPixels.Read);
            Assert.That(read, Is.Not.Null);
            Assert.That(WGVisorParts.Find(read!), Is.EqualTo(part));

            var plain = rig.Clone();
            WGVisorParts.Set(plain, 0, false);
            Assert.That(BodyRigCodec.Encode(plain, false)[4], Is.LessThan(12), "the hash of every other body would change.");

            var two = rig.Clone();
            two.Parts.Add(two.Parts[part].Clone());
            Assert.That(BodyRigRules.Validate(two, BodyRigRules.Limits.Widest), Is.EqualTo("wg-body-rig-error-visors"));

            var torso = plain.Clone();
            torso.Parts[0].Visor = true;
            Assert.That(BodyRigRules.Validate(torso, BodyRigRules.Limits.Widest), Is.EqualTo("wg-body-rig-error-visor-kind"));

            // The byte that says it is a visor comes after the part's text and what it wears, once for each part.
            var hostile = BodyRigCodec.Encode(rig, false);
            var name = System.Text.Encoding.UTF8.GetByteCount(rig.Parts[0].Name);
            var at = 10 + 1 + name + 3 + BodyRigRules.WarpedSlots.Length + 2 + (rig.Parts[0].Tint == BodyRigTint.Custom ? 3 : 0) + 1;
            Assert.That(hostile[at], Is.Zero);
            hostile[at] = 7;
            Assert.That(BodyRigCodec.Decode(hostile, BodyRigPixels.Read), Is.Null);

            // The studio keeps to it.
            Assert.That(StudioBody.CanMerge(rig, part), Is.False, "merging would take the visor off without a word.");
            var copied = rig.Clone();
            StudioBody.Duplicate(copied, part, text => text);
            Assert.That(copied.Parts.Count(other => other.Visor), Is.EqualTo(1));
            StudioBody.SetKind(rig, part, BodyRigKind.Segment);
            Assert.That(WGVisorParts.Find(rig), Is.EqualTo(-1));
        });
    }

    /// <summary>Headgear covers a visor on the head, unless the body draws it nowhere, and none that is elsewhere.</summary>
    [Test]
    public async Task HeadgearCoversWhatIsOnTheHead()
    {
        await Client.WaitAssertion(() =>
        {
            var rig = Template(string.Empty);
            var part = WGVisorParts.Find(rig);
            var doll = Doll("Protogen", string.Empty);
            var humanoid = CEntMan.GetComponent<HumanoidAppearanceComponent>(doll);
            Assert.That(WGVisorParts.IsUnderHeadgear(rig, part, humanoid, SlotFlags.All), Is.False);
            humanoid.HiddenLayers[HumanoidVisualLayers.Snout] = SlotFlags.HEAD;
            Assert.That(WGVisorParts.IsUnderHeadgear(rig, part, humanoid, SlotFlags.All), Is.True);

            var hidden = rig.Clone();
            hidden.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Hidden = true });
            Assert.That(WGVisorParts.IsUnderHeadgear(hidden, part, humanoid, SlotFlags.All), Is.False, "a helmet that isn't drawn covers it.");
            humanoid.HiddenLayers[HumanoidVisualLayers.Snout] |= SlotFlags.MASK;
            Assert.That(WGVisorParts.IsUnderHeadgear(hidden, part, humanoid, SlotFlags.All), Is.True);

            rig.Parts[part].Parent = rig.Parts.FindIndex(other => other.Kind == BodyRigKind.Torso);
            Assert.That(WGVisorParts.IsUnderHeadgear(rig, part, humanoid, SlotFlags.All), Is.False, "a helmet covers a visor on the chest.");
            Assert.That(WGVisorParts.IsUnderGarment(rig, part, "jumpsuit"), Is.True);
            rig.Parts[part].WearAll(BodyRigWear.None);
            Assert.That(WGVisorParts.IsUnderGarment(rig, part, "jumpsuit"), Is.False, "clothing is cut away there.");
            CEntMan.DeleteEntity(doll);
        });
    }

    private bool IsWorn(NetEntity net)
    {
        return CEntMan.TryGetEntity(net, out var uid) && CEntMan.System<ClientBodyRigSystem>().IsWorn(uid.Value);
    }

    private EntityUid Doll(string species, string visor)
    {
        var lobby = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
        return lobby.LoadProfileEntity(HumanoidCharacterProfile.DefaultWithSpecies(species).WithVisor(visor), null, false);
    }

    /// <summary>The body a Protogen starts a custom one from.</summary>
    private BodyRigData Template(string visor)
    {
        var doll = Doll("Protogen", visor);
        var rig = CEntMan.System<ClientBodyRigSystem>().Template("Protogen", CEntMan.GetComponent<HumanoidAppearanceComponent>(doll).Sex, doll)!;
        CEntMan.DeleteEntity(doll);
        return rig.Clone();
    }

    private async Task<(bool OnBody, bool OnHead, RSI? Rsi)> Look(NetEntity net)
    {
        (bool, bool, RSI?) look = default;
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(net, out var uid), Is.True, "the client doesn't have the Protogen.");
            look = LookOf(uid!.Value);
        });
        return look;
    }

    private List<BodyRigDepth> ShownDepths(EntityUid uid)
    {
        var sprites = CEntMan.System<SpriteSystem>();
        var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
        return Enum.GetValues<BodyRigDepth>()
            .Where(depth => sprites.TryGetLayer((uid, sprite), WGProtogenVisorSystem.BodyLayers[(int) depth].Glow, out var layer, false) && layer.Visible)
            .ToList();
    }

    /// <summary>Whether a face shows on a custom body or on the Protogen's own head, and its sprite.</summary>
    private (bool OnBody, bool OnHead, RSI? Rsi) LookOf(EntityUid uid)
    {
        var sprites = CEntMan.System<SpriteSystem>();
        var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
        RSI? rsi = null;
        foreach (var (_, glow) in WGProtogenVisorSystem.BodyLayers)
        {
            if (sprites.TryGetLayer((uid, sprite), glow, out var layer, false) && layer.Visible)
                rsi = layer.RSI;
        }

        var head = sprites.TryGetLayer((uid, sprite), WGProtogenVisorSystem.GlowLayer, out var own, false) && own.Visible;
        return (rsi != null, head, rsi);
    }

    private static void Fill(byte[] sheet, int canvas, int facing, UIBox2i box)
    {
        for (var y = box.Top; y < box.Bottom; y++)
        {
            for (var x = box.Left; x < box.Right; x++)
            {
                Array.Fill(sheet, byte.MaxValue, BodyRigRules.PixelIndex(canvas, facing, x, y), 4);
            }
        }
    }

    private static int Lit(WGVisorPicture picture, byte[] sheet, int facing)
    {
        var count = 0;
        for (var y = 0; y < picture.Size; y++)
        {
            for (var x = 0; x < picture.Size; x++)
            {
                if (sheet[BodyRigRules.PixelIndex(picture.Size, facing, x, y) + 3] > 0)
                    count++;
            }
        }

        return count;
    }

    private static void CheckInside(BodyRigData rig, int part, BodyRigPart cover, WGVisorCut cut, WGVisorPicture picture, int frame, int facing, string mood)
    {
        for (var y = 0; y < picture.Size; y++)
        {
            for (var x = 0; x < picture.Size; x++)
            {
                var index = BodyRigRules.PixelIndex(picture.Size, facing, x, y) + 3;
                var drawn = picture.Lit[frame][index] > 0 || picture.Glow[frame][index] > 0;
                var atX = cut.Corner.X + x / cut.Detail;
                var atY = cut.Corner.Y + y / cut.Detail;
                var there = atX < rig.Canvas && atY < rig.Canvas
                    && BodyRigRules.Opaque(rig.Parts[part], rig.Canvas, facing, atX, atY)
                    && !BodyRigRules.Opaque(cover, rig.Canvas, facing, atX, atY);
                if (drawn != there)
                    Assert.Fail($"{mood}, facing {facing}: pixel {x}, {y} is {(drawn ? "outside the outline or covered" : "missing")}.");
            }
        }
    }
}
