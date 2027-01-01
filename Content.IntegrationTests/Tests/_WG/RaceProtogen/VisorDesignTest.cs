#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._Mono.Company;
using Content.Client._WG.CharacterStudio.UI;
using Content.Client._WG.RaceProtogen;
using Content.Client._WG.RaceProtogen.UI;
using Content.Client.Humanoid;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Mono.Persistence;
using Content.Server.Database;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.RaceProtogen;

/// <summary>A visor made in the creator: what the server keeps of it, how it is saved, and what a client draws.</summary>
[TestFixture]
[TestOf(typeof(WGVisorCode))]
public sealed class VisorDesignTest : WolfmedGameTest
{
    private const string Happy = "WGVisorHappy";
    private static readonly ProtoId<WGVisorMoodPrototype> HappyMood = Happy;
    private static readonly ProtoId<WGVisorMoodPrototype> Laugh = "WGVisorLaugh";
    private static readonly ProtoId<WGVisorMoodPrototype> Rest = "WGVisorRest";
    private static readonly ProtoId<WGVisorMoodPrototype> Sad = "WGVisorSad";
    private static readonly ProtoId<WGVisorHeadPrototype> Head = "WGVisorHeadProtogen";
    private static readonly ProtoId<SpeciesPrototype> Species = "Protogen";
    private const string Marking = "ProtogenVisor-visor_protogen";

    [Test]
    public async Task ReadsBackWhatItWrites()
    {
        await Server.WaitAssertion(() =>
        {
            var design = Design();
            var code = WGVisorCode.Write(design, SProtoMan);
            Assert.That(WGVisorCode.Clean(code, SProtoMan), Is.EqualTo(code));

            var read = WGVisorCode.Read(code, SProtoMan)!;
            Assert.Multiple(() =>
            {
                Assert.That(read.Outline, Is.EqualTo(design.Outline));
                Assert.That((read.Width, read.Tilt, read.Wrap), Is.EqualTo((design.Width, design.Tilt, design.Wrap)));
                Assert.That(read.Screen, Is.EqualTo(Color.Red));
                Assert.That(read.Idle, Is.EqualTo(WGVisorIdle.Bob));
                Assert.That(read.Faces.Keys, Is.EqualTo(new[] { Happy }));
                Assert.That(read.Faces[Happy].Part(0).Shape, Is.EqualTo("WGVisorGlyphHeart"));
                Assert.That(read.Faces[Happy].Part(0).Color, Is.EqualTo(Color.Lime));
                Assert.That(read.Faces[Happy].Screen, Is.Null);
            });

            // A laugh takes the face made for happy, and a mood nobody touched the one it comes with.
            var laugh = SProtoMan.Index(Laugh);
            var sad = SProtoMan.Index(Sad);
            Assert.That(read.FaceOf(laugh, SProtoMan), Is.SameAs(read.Faces[Happy]));
            Assert.That(read.FaceOf(sad, SProtoMan), Is.SameAs(sad.Face));
        });
    }

    /// <summary>
    /// A visor saved before there were materials and speeds reads and writes as it did. What was added comes last in its group,
    /// where a build from before doesn't look.
    /// </summary>
    [Test]
    public async Task ALineFromBeforeStaysAsItIs()
    {
        await Server.WaitAssertion(() =>
        {
            const string old = "1|Wedge,110,100,0,0,3,0,120|FF0000,7FE0FF,5C646E,1,1,4,2,1,1,2,0"
                               + "|Happy:-;Heart,,1,1,10,4,0,0,0,00FF00,1;,,0,1,10,4,0,0,0,-,1;,,0,1,10,4,0,0,0,-,1;,,0,1,10,4,0,0,0,-,1";
            var read = WGVisorCode.Read(old, SProtoMan)!;
            Assert.That(WGVisorCode.Write(read, SProtoMan), Is.EqualTo(old).IgnoreCase);
            Assert.That((read.Material, read.Speed, read.Strength), Is.EqualTo((WGVisorMaterial.Glass, 2, 2)));
            Assert.That(read.Faces[Happy].Motion, Is.Null);
            var happy = SProtoMan.Index(HappyMood);
            Assert.That(read.MotionOf(happy, SProtoMan), Is.EqualTo(new WGVisorMotion(WGVisorIdle.Bob, 2, 2)), "a mood doesn't move as at rest.");

            read.Material = WGVisorMaterial.Nanites;
            read.Speed = 3;
            read.Faces[Happy].Motion = new WGVisorMotion(WGVisorIdle.Sway, 1, 3);
            var added = WGVisorCode.Write(read, SProtoMan);
            var before = old.Split('|');
            var after = added.Split('|');
            Assert.That(after, Has.Length.EqualTo(before.Length));
            for (var i = 0; i < before.Length; i++)
            {
                Assert.That(after[i], Does.StartWith(before[i]).IgnoreCase, "a build from before reads something else.");
            }

            var again = WGVisorCode.Read(added, SProtoMan)!;
            Assert.That((again.Material, again.Speed, again.Strength), Is.EqualTo((WGVisorMaterial.Nanites, 3, 2)));
            Assert.That(again.MotionOf(happy, SProtoMan), Is.EqualTo(new WGVisorMotion(WGVisorIdle.Sway, 1, 3)));

            var wild = WGVisorCode.Read(old.Replace("2,0|", "2,0,99,-5,x|") + ";77,0,9", SProtoMan)!;
            Assert.That((wild.Material, wild.Speed, wild.Strength), Is.EqualTo((WGVisorMaterial.Hologram, 1, 2)));
            Assert.That(wild.Faces[Happy].Motion, Is.EqualTo(new WGVisorMotion(WGVisorIdle.Scan, 1, 3)));
        });
    }

    [Test]
    public async Task HostileVisorsAreCutToSize()
    {
        await Server.WaitAssertion(() =>
        {
            var wild = WGVisorCode.Clean(
                "1|Nothing,99999,-99999,50,-50,x,2147483648,|red,12345,#######,9,7,-4,400,0,yes,200,"
                + "|Happy:zzz;Heart,<b>hi</b>,1,0,900,-3,99,-99,40,00FF00,0;Heart|Happy:-|Nobody:-;Heart|Dark|Sad", SProtoMan);
            var read = WGVisorCode.Read(wild, SProtoMan)!;
            var part = read.Faces[Happy].Part(0);
            Assert.Multiple(() =>
            {
                Assert.That(read.Outline, Is.EqualTo(WGVisorDesign.DefaultOutline));
                Assert.That((read.Width, read.Height, read.Side, read.Drop), Is.EqualTo((130, 50, 3, -4)));
                Assert.That((read.Tilt, read.Curve, read.Wrap), Is.EqualTo((0, 0, 100)), "what can't be read is the default.");
                Assert.That((read.Rim, read.Shine, read.Scanlines, read.Pixel), Is.EqualTo((2, 0, 10, 1)));
                Assert.That(Enum.IsDefined(read.Idle));
                Assert.That(read.Faces.Keys, Is.EqualTo(new[] { Happy }), "a mood that doesn't exist or has no face got in.");
                Assert.That((part.Size, part.Spacing, part.Side, part.Drop, part.Turn), Is.EqualTo((30, 0, 10, -10, 9)));
                Assert.That(part.Other, Is.Empty);
                Assert.That(wild, Does.Not.Contain("hi").And.Not.Contain("red").And.Not.Contain("@"));
                Assert.That(WGVisorCode.Clean(wild, SProtoMan), Is.EqualTo(wild));
            });

            foreach (var junk in new[] { "", "visor", "1", "1|", "2|Classic|FFFFFF", new string('1', 100000), "1||" + new string('|', 7000) })
            {
                Assert.That(WGVisorCode.Clean(junk, SProtoMan), Is.Empty, junk.Length > 20 ? "a long one" : junk);
            }
        });
    }

    [Test]
    public async Task OnlyASpeciesWithAVisorKeepsIt()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var session = Server.PlayerMan.Sessions.First();
            var collection = Server.ResolveDependency<IDependencyCollection>();
            var code = WGVisorCode.Write(Design(), SProtoMan);
            var protogen = HumanoidCharacterProfile.DefaultWithSpecies("Protogen").WithVisor(code);
            Assert.That(protogen.MemberwiseEquals(protogen.WithVisor("")), Is.False, "the visor is part of the profile.");

            var kept = protogen.Clone();
            kept.EnsureValid(session, collection);
            Assert.That(kept.Visor, Is.EqualTo(code));

            var human = protogen.WithSpecies("Human");
            human.EnsureValid(session, collection);
            Assert.That(human.Visor, Is.Empty, "a Human kept the visor of a Protogen.");

            var plain = HumanoidCharacterProfile.DefaultWithSpecies("Protogen");
            plain.EnsureValid(session, collection);
            Assert.That(plain.Visor, Is.Empty, "a Protogen without a visor of its own got one.");

            var humanoids = SEntMan.System<SharedHumanoidAppearanceSystem>();
            var body = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            humanoids.LoadProfile(body, kept);
            var clone = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            humanoids.CloneAppearance(body, clone);
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(clone).Visor, Is.EqualTo(code));

            humanoids.LoadProfile(body, plain);
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(body).Visor, Is.Empty, "the last character's visor stayed on.");
        });
    }

    [Test]
    public async Task TheDatabaseKeepsIt()
    {
        var cfg = Server.ResolveDependency<IConfigurationManager>();
        var log = Server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        builder.UseSqlite(connection);
        var db = new ServerDbSqlite(() => builder.Options, true, cfg, true, log);

        var plain = HumanoidCharacterProfile.DefaultWithSpecies("Protogen");
        var code = WGVisorCode.Write(Design(), SProtoMan);
        var user = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(user, plain.WithVisor(code).WithDensity(0.9f));
        await db.SaveCharacterSlotAsync(user, plain, 1);

        var prefs = await db.GetPlayerPreferencesAsync(user);
        var own = (HumanoidCharacterProfile) prefs!.Characters[0];
        Assert.Multiple(() =>
        {
            Assert.That(own.Visor, Is.EqualTo(code));
            Assert.That(own.Density, Is.EqualTo(0.9f).Within(0.001f));
            Assert.That(own.Appearance.Markings.Select(marking => marking.MarkingId),
                Is.EqualTo(plain.Appearance.Markings.Select(marking => marking.MarkingId)), "the visor was read as a marking.");
            Assert.That(((HumanoidCharacterProfile) prefs.Characters[1]).Visor, Is.Empty);
        });
    }

    /// <summary>Every outline and every face the game brings draws something, and nothing leaves the head.</summary>
    [Test]
    public async Task EveryShapeStaysOnTheHead()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var head = prototypes.Index(Head);
            foreach (var mood in WGVisorCode.Moods(prototypes))
            {
                var picture = Draw(new WGVisorDesign(), mood, head, prototypes, false);
                Assert.That(picture.Glow[0].Any(value => value > 0), $"{mood.ID} has no face.");
                Assert.That(picture.Lit, Has.Count.EqualTo(picture.Delays.Count));
                foreach (var part in mood.Face?.Parts ?? new List<WGVisorPart>())
                {
                    Assert.That(part.Shape == string.Empty || prototypes.HasIndex<WGVisorGlyphPrototype>(part.Shape), $"{mood.ID} has no {part.Shape}.");
                }
            }

            var rest = prototypes.Index(Rest);
            foreach (var outline in prototypes.EnumeratePrototypes<WGVisorOutlinePrototype>())
            {
                foreach (var (width, height, tilt) in new[] { (60, 50, 0), (100, 100, 0), (130, 130, -10), (130, 130, 10) })
                {
                    var design = new WGVisorDesign { Outline = outline.ID, Width = width, Height = height, Tilt = tilt, Side = 3, Drop = -4 };
                    var picture = Draw(design, rest, head, prototypes, true);
                    Assert.That(picture.Delays, Has.Count.EqualTo(1), "it moves with reduced motion on.");
                    foreach (var facing in new[] { 0, 2, 3 })
                    {
                        Assert.That(CountPixels(picture, facing, head, out var outside), Is.GreaterThan(0), $"{outline.ID} draws nothing.");
                        Assert.That(outside, Is.Zero, $"{outline.ID} leaves the head.");
                    }

                    Assert.That(CountPixels(picture, 1, head, out _), Is.Zero, "the back of the head has a visor.");
                }
            }
        });
    }

    /// <summary>
    /// Every mouth shows in every mood, at each pixel size and in each frame of the strongest animations. A line shrunk below a
    /// pixel once fell between two of them, and one near the edge was carried off the screen.
    /// </summary>
    [Test]
    public async Task EveryMouthShowsInEveryMood([Values("Protogen", "Synth", "IPC")] string species, [Values(1, 2, 3)] int pixel)
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var visor = WGVisorCode.VisorOf(species, prototypes, CEntMan.ComponentFactory)!;
            var head = prototypes.Index(visor.Head ?? visor.Heads.Values.First());
            var design = WGVisorCode.Read(visor.Start, prototypes) ?? new WGVisorDesign();
            design.Material = WGVisorMaterial.Glass;
            design.Pixel = pixel;
            design.Blink = true;
            design.Strength = WGVisorDesign.StrengthRange.Max;
            var mouths = prototypes.EnumeratePrototypes<WGVisorGlyphPrototype>().Where(glyph => glyph.Group == WGVisorGlyphGroup.Mouth).ToList();
            Assert.That(mouths, Has.Count.GreaterThan(5));
            Assert.Multiple(() =>
            {
                foreach (var mood in WGVisorCode.Moods(prototypes))
                {
                    var brought = WGVisorDesign.DefaultFace(mood, prototypes).Copy();
                    // Only the mouth, as the eyes lie over it in some of the coarse ones.
                    var mouth = brought.Parts[1];
                    mouth.Color = Color.Lime;
                    design.Faces.Clear();
                    design.Faces[mood.ID] = new WGVisorFace { Parts = new List<WGVisorPart> { new(), mouth } };
                    foreach (var glyph in mouths)
                    {
                        mouth.Shape = glyph.ID;
                        foreach (var idle in new[] { WGVisorIdle.None, WGVisorIdle.Bob, WGVisorIdle.Sway })
                        {
                            design.Idle = idle;
                            var picture = Draw(design, mood, head, prototypes, false);
                            for (var frame = 0; frame < picture.Delays.Count; frame++)
                            {
                                Assert.That(CountGreen(picture, frame, 0), Is.GreaterThan(frame == 0 ? 1 : 0), $"{glyph.ID} in {mood.ID}, {idle}, frame {frame}");
                                Assert.That(CountGreen(picture, frame, 2), Is.GreaterThan(0), $"{glyph.ID} in {mood.ID}, {idle}, frame {frame}, side");
                            }
                        }
                    }
                }
            });
        });
    }

    /// <summary>Each material looks different, moves only with the face, and never with reduced motion on.</summary>
    [Test]
    public async Task MaterialsAndSpeeds()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var head = prototypes.Index(Head);
            var rest = prototypes.Index(Rest);
            var seen = new List<byte[]>();
            foreach (var material in Enum.GetValues<WGVisorMaterial>())
            {
                var design = new WGVisorDesign { Material = material, Idle = WGVisorIdle.Breathe };
                var still = Draw(design, rest, head, prototypes, true);
                Assert.That(still.Delays, Has.Count.EqualTo(1), $"{material} moves with reduced motion on.");
                Assert.That(seen.Any(other => other.SequenceEqual(still.Lit[0])), Is.False, $"{material} looks like another.");
                seen.Add(still.Lit[0]);
                Assert.That(Draw(design, rest, head, prototypes, false).Delays, Has.Count.EqualTo(9), $"{material} takes more frames.");
            }

            var lengths = new List<float>();
            foreach (var speed in new[] { 1, 2, 3 })
            {
                var picture = Draw(new WGVisorDesign { Idle = WGVisorIdle.Bob, Speed = speed }, rest, head, prototypes, false);
                Assert.That(picture.Delays, Has.Count.EqualTo(9));
                Assert.That(picture.Delays, Has.All.GreaterThan(0.1f));
                lengths.Add(picture.Delays.Sum());
            }

            Assert.That(lengths, Is.Ordered.Descending);

            // A mood with an animation of its own has that, and the others the one at rest.
            var mixed = new WGVisorDesign();
            var happy = prototypes.Index(HappyMood);
            mixed.Faces[Happy] = WGVisorDesign.DefaultFace(happy, prototypes).Copy();
            mixed.Faces[Happy].Motion = new WGVisorMotion(WGVisorIdle.Bob, 2, 2);
            Assert.That(Draw(mixed, happy, head, prototypes, false).Delays, Has.Count.EqualTo(9));
            Assert.That(Draw(mixed, rest, head, prototypes, false).Delays, Has.Count.EqualTo(2), "at rest it only blinks.");
        });
    }

    [Test]
    public async Task AClientDrawsTheFaceOfEachMood()
    {
        var map = await CreateTestMap();
        EntityUid protogen = default;
        await Server.WaitPost(() =>
        {
            protogen = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Protogen");
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(protogen, profile);
        });
        await Pair.RunTicksSync(10);

        var net = SEntMan.GetNetEntity(protogen);
        Assert.That(await Look(net), Is.EqualTo((true, false, (RSI?) null)), "a Protogen without a visor of its own looks different.");

        await Server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Protogen").WithVisor(WGVisorCode.Write(Design(), SProtoMan));
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(protogen, profile);
        });
        await Pair.RunTicksSync(10);
        var rest = await Look(net);
        Assert.That((rest.Marking, rest.Own), Is.EqualTo((false, true)), "the visor didn't take the place of its marking.");

        await Server.WaitAssertion(() =>
        {
            var visor = SEntMan.GetComponent<WGProtogenVisorComponent>(protogen);
            Assert.That(SEntMan.System<Content.Server._WG.RaceProtogen.Visor.WGProtogenVisorSystem>().TryHold((protogen, visor), Happy), Is.True);
        });
        await Pair.RunTicksSync(10);
        var happy = await Look(net);
        Assert.That(happy.Own, Is.True);
        Assert.That(happy.Rsi, Is.Not.Null.And.Not.SameAs(rest.Rsi), "the mood has no face of its own.");

        await Server.WaitAssertion(() =>
        {
            var mask = SEntMan.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(protogen, mask, "mask", silent: true, force: true), Is.True);
        });
        await RunSeconds(1.5f);
        Assert.That((await Look(net)).Own, Is.False, "it shows through a gas mask.");

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(protogen, "mask", silent: true, force: true), Is.True));
        await RunSeconds(1.5f);
        var again = await Look(net);
        Assert.That((again.Own, again.Rsi), Is.EqualTo((true, happy.Rsi)), "the face didn't come back, or was drawn twice.");
    }

    [Test]
    public async Task TheCreatorOffersItToAProtogen()
    {
        await Client.WaitAssertion(() =>
        {
            var editor = NewEditor();
            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), null);
            Assert.That(Within(editor).OfType<WGVisorEditor>(), Is.Empty, "a Human has a Visor tab.");

            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Protogen"), null);
            var visors = Within(editor).OfType<WGVisorEditor>().Single();
            Assert.That(editor.Profile!.Visor, Is.Empty, "opening the creator changed the character.");

            Toggle(Within(visors).OfType<CheckBox>().Single(box => box.Name == "OwnVisor"), true);
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(editor.Profile!.Visor, Is.EqualTo(WGVisorCode.Write(new WGVisorDesign(), prototypes)));

            // Everything in the tab stands for a value of the visor, so showing one must not change it.
            var code = WGVisorCode.Write(Design(), prototypes);
            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Protogen").WithVisor(code), null);
            Assert.That(editor.Profile!.Visor, Is.EqualTo(code));

            Press(Within(visors).OfType<Button>().Single(button => button.Name == "CopyFace"));
            var copied = WGVisorCode.Read(editor.Profile!.Visor, prototypes)!;
            Assert.That(copied.Faces.Keys, Is.EquivalentTo(new[] { Rest.Id, Happy }), "a copied face didn't go to the mood shown.");
            Press(Within(visors).OfType<Button>().Single(button => button.Name == "ResetFace"));
            Assert.That(editor.Profile!.Visor, Is.EqualTo(code), "the mood's face didn't go back.");

            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), null);
            Assert.That(Within(editor).OfType<WGVisorEditor>(), Is.Empty, "the tab stayed for a Human.");
        });
    }

    /// <summary>An IPC and a Synth have the tab, off until it is ticked, and each starts with the look of its own species.</summary>
    [Test]
    public async Task TheCreatorOffersItToMachines()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var editor = NewEditor();
            var tabs = editor.FindControl<TabContainer>("TabContainer");
            foreach (var species in new[] { "IPC", "Synth", "Protogen", "IPC" })
            {
                editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies(species), null);
                var visors = Within(editor).OfType<WGVisorEditor>().Single();
                Assert.That(tabs.Children.Count(tab => tab.Name == "VisorTab"), Is.EqualTo(1));
                Assert.That(OwnBox(visors).Pressed, Is.False, $"{species} got one unasked.");
                Assert.That(editor.Profile!.Visor, Is.Empty);

                Toggle(OwnBox(visors), true);
                var start = WGVisorCode.VisorOf(species, prototypes, CEntMan.ComponentFactory)!.Start;
                var fresh = WGVisorCode.Read(start, prototypes) ?? new WGVisorDesign();
                Assert.That(editor.Profile!.Visor, Is.EqualTo(WGVisorCode.Write(fresh, prototypes)), species);
                CheckHead(visors, true, $"a new {species}");
            }

            // The window beside the studio looks for the same head.
            var controller = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<CharacterStudioUIController>();
            var studio = controller.OpenBody(() => editor.Profile, _ => { }, null)!;
            controller.EditVisor!(studio);
            CheckHead(Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGVisorWindow>().Single().Editor, true, "the window");
            studio.Release();
            studio.Close();

            // A head that was picked and is no monitor.
            var ipc = HumanoidCharacterProfile.DefaultWithSpecies("IPC");
            var markings = ipc.Appearance.Markings.Append(new Marking("CyberLimbsMarkingMorpheusHeadAlt", 1)).ToList();
            editor.SetProfile(ipc.WithCharacterAppearance(ipc.Appearance.WithMarkings(markings)), null);
            CheckHead(Within(editor).OfType<WGVisorEditor>().Single(), false, "a bare head");
            editor.SetProfile(ipc, null);
            Toggle(OwnBox(Within(editor).OfType<WGVisorEditor>().Single()), true);

            // The animation of a mood stays with that mood.
            var tabOfIpc = Within(editor).OfType<WGVisorEditor>().Single();
            Press(Within(tabOfIpc).OfType<ContainerButton>().Single(button => button.Name == $"Mood{Happy}"));
            Toggle(Within(tabOfIpc).OfType<CheckBox>().Single(box => box.Name == "OwnMotion"), true);
            var moved = WGVisorCode.Read(editor.Profile!.Visor, prototypes)!;
            Assert.That(moved.Faces[Happy].Motion, Is.Not.Null);
            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), null);
        });
    }

    /// <summary>In a narrow window nothing runs out of the editor, and in a low one the moods scroll along with the rest.</summary>
    [Test]
    public async Task ItFitsASmallScreen([Values(300f, 620f)] float height)
    {
        await Client.WaitAssertion(() =>
        {
            const float width = 505f;
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var visor = WGVisorCode.VisorOf("IPC", prototypes, CEntMan.ComponentFactory)!;
            var editor = new WGVisorEditor(visor);
            var root = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot;
            root.AddChild(editor);
            editor.SetVisor(WGVisorCode.Clean(visor.Start, prototypes), Color.White, WGVisorBase.Head, prototypes.Index(visor.Heads.Values.First()), null);
            var update = typeof(WGVisorEditor).GetMethod("FrameUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!;
            for (var i = 0; i < 2; i++)
            {
                editor.Measure(new Vector2(width, height));
                editor.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(width, height)));
                update.Invoke(editor, new object[] { new FrameEventArgs(0f) });
            }

            var buttons = Within(editor).Where(control => control is BaseButton or WGVisorShapeButton && control.VisibleInTree).ToList();
            Assert.That(buttons, Has.Count.GreaterThan(60));
            Assert.Multiple(() =>
            {
                foreach (var button in buttons)
                {
                    Assert.That(button.GlobalPosition.X + button.Size.X, Is.LessThanOrEqualTo(editor.GlobalPosition.X + width), $"{button.Name} is cut off.");
                }
            });
            var note = Within(editor).Single(control => control.Name == "VisorNote");
            Assert.That(Above(note).OfType<ScrollContainer>().Any(), Is.EqualTo(height < 500), "the moods are in the wrong place.");
            root.RemoveChild(editor);
        });

        static IEnumerable<Control> Above(Control control)
        {
            for (var above = control.Parent; above != null; above = above.Parent)
            {
                yield return above;
            }
        }
    }

    /// <summary>The tab comes before the one with saved items, so that either can go while a later page is open.</summary>
    [Test]
    public async Task TheTabComesAndGoesBesideSavedItems([Values] bool onVisor)
    {
        var map = await CreateTestMap();
        var data = string.Empty;
        await Server.WaitAssertion(() =>
        {
            var item = SEntMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            Assert.That(SEntMan.System<PersistentProfileSystem>().TrySerializeEntity(item, out data), Is.True);
        });

        await Client.WaitAssertion(() =>
        {
            var editor = NewEditor();
            var protogen = HumanoidCharacterProfile.DefaultWithSpecies("Protogen");
            var saver = protogen.WithPersistentData(protogen.Flags, protogen.Components, new[] { new PersistentProfileItem(data, false) });
            var tabs = editor.FindControl<TabContainer>("TabContainer");
            editor.SetProfile(protogen, null);
            var plain = tabs.ChildCount;
            editor.SetProfile(saver, null);
            Assert.That(tabs.ChildCount, Is.EqualTo(plain + 1), "the saved items have no tab.");
            Assert.That(tabs.GetChild(plain - 1).Name, Is.EqualTo("VisorTab"));

            tabs.CurrentTab = onVisor ? plain - 1 : plain;
            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), null);
            Assert.That(tabs.ChildCount, Is.EqualTo(plain - 1));
            Assert.That(tabs.CurrentTab, Is.LessThan(tabs.ChildCount));

            // The other way around: the saved items are there first.
            var human = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            editor.SetProfile(human.WithPersistentData(human.Flags, human.Components, saver.Items), null);
            tabs.CurrentTab = tabs.ChildCount - 1;
            editor.SetProfile(saver, null);
            Assert.That(tabs.GetChild(plain - 1).Name, Is.EqualTo("VisorTab"));
            Assert.That(tabs.GetChild(tabs.CurrentTab).Visible, Is.True, "the page that is open isn't shown.");
            editor.SetProfile(human, null);
        });
    }

    /// <summary>The tab and the window beside the studio show the same visor, and one that was switched off stays with its character.</summary>
    [Test]
    public async Task TheTabAndTheWindowKeepInStep()
    {
        CharacterStudioWindow studio = default!;
        HumanoidProfileEditor editor = default!;
        WGVisorEditor tab = default!, beside = default!;
        var code = string.Empty;
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            code = WGVisorCode.Write(Design(), Client.ResolveDependency<IPrototypeManager>());
            editor = NewEditor();
            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Protogen").WithVisor(code), null);
            tab = Within(editor).OfType<WGVisorEditor>().Single();
            var controller = ui.GetUIController<CharacterStudioUIController>();
            studio = controller.OpenBody(() => editor.Profile, _ => { }, null)!;
            controller.EditVisor!(studio);
            beside = ui.WindowRoot.Children.OfType<WGVisorWindow>().Single().Editor;
            Assert.That(OwnBox(beside).Pressed, Is.True);

            Toggle(OwnBox(beside), false);
            Assert.That(editor.Profile!.Visor, Is.Empty);
            Assert.That(OwnBox(tab).Pressed, Is.False, "the tab didn't follow the window.");
            Toggle(OwnBox(tab), true);
            Assert.That(OwnBox(beside).Pressed, Is.True, "the window didn't follow the tab.");
            Toggle(OwnBox(beside), false);
        });
        await Pair.RunTicksSync(30);

        await Client.WaitAssertion(() =>
        {
            Assert.That(StudioDoll(studio).Visor, Is.Empty, "the studio's dolls kept the old visor.");

            // Left by the creator, the studio keeps what its own character had.
            studio.Release();
            Toggle(OwnBox(tab), true);
            studio.ShowVisor(null);
            Assert.That(editor.Profile!.Visor, Is.Not.Empty);
            Assert.That(StudioDoll(studio).Visor, Is.Empty, "the next character's visor went to the studio.");
            Assert.That(Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGVisorWindow>(), Is.Empty);
            studio.Close();

            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Protogen").WithVisor(code), null);
            Toggle(OwnBox(tab), false);
            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Protogen"), null);
            Toggle(OwnBox(tab), true);
            Assert.That(editor.Profile!.Visor, Is.EqualTo(WGVisorCode.Write(new WGVisorDesign(), Client.ResolveDependency<IPrototypeManager>())),
                "the last character's visor came along.");
        });
    }

    /// <summary>Whether an editor shows the head of the character, or says that it has no screen.</summary>
    private static void CheckHead(WGVisorEditor editor, bool there, string what)
    {
        var note = Within(editor).OfType<RichTextLabel>().Single(label => label.Name == "VisorNote").GetMessage();
        Assert.That(note?.Contains("This head has no screen"), Is.EqualTo(!there), $"the note of {what}: {note}");
        Assert.That(Within(editor).OfType<WGVisorView>().Single().Visible, Is.EqualTo(there), $"the preview of {what}");
    }

    private static CheckBox OwnBox(WGVisorEditor editor)
    {
        return Within(editor).OfType<CheckBox>().Single(box => box.Name == "OwnVisor");
    }

    private HumanoidAppearanceComponent StudioDoll(CharacterStudioWindow studio)
    {
        var doll = (EntityUid?) typeof(CharacterStudioWindow).GetField("_body", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(studio);
        return CEntMan.GetComponent<HumanoidAppearanceComponent>(doll!.Value);
    }

    /// <summary>The doll of the creator draws the visor and the mood that is being edited.</summary>
    [Test]
    public async Task TheDollShowsIt()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var doll = CEntMan.Spawn(prototypes.Index(Species).DollPrototype, MapCoordinates.Nullspace);
            var humanoids = CEntMan.System<HumanoidAppearanceSystem>();
            humanoids.LoadProfile(doll, HumanoidCharacterProfile.DefaultWithSpecies("Protogen").WithVisor(WGVisorCode.Write(Design(), prototypes)));
            var rest = LookOf(doll);
            CEntMan.System<WGProtogenVisorSystem>().Preview(doll, Happy);
            var happy = LookOf(doll);
            Assert.That((rest.Own, happy.Own), Is.EqualTo((true, true)));
            Assert.That(happy.Rsi, Is.Not.SameAs(rest.Rsi));

            CEntMan.System<WGProtogenVisorSystem>().Preview(doll, null);
            humanoids.LoadProfile(doll, HumanoidCharacterProfile.DefaultWithSpecies("Protogen"));
            var plain = LookOf(doll);
            Assert.That((plain.Marking, plain.Own), Is.EqualTo((true, false)), "the marking didn't come back.");
            CEntMan.DeleteEntity(doll);
        });
    }

    private HumanoidProfileEditor NewEditor()
    {
        return new HumanoidProfileEditor(
                Client.ResolveDependency<IClientPreferencesManager>(),
                Client.ResolveDependency<IConfigurationManager>(),
                Client.ResolveDependency<IEntityManager>(),
                Client.ResolveDependency<IFileDialogManager>(),
                Client.ResolveDependency<ILogManager>(),
                Client.ResolveDependency<IPlayerManager>(),
                Client.ResolveDependency<IPrototypeManager>(),
                Client.ResolveDependency<IResourceCache>(),
                Client.ResolveDependency<JobRequirementsManager>(),
                Client.ResolveDependency<MarkingManager>(),
                Client.ResolveDependency<CompanyManager>());
    }

    private static WGVisorDesign Design()
    {
        var design = new WGVisorDesign
        {
            Outline = "WGVisorOutlineWedge",
            Width = 110,
            Tilt = 3,
            Wrap = 120,
            Screen = Color.Red,
            Idle = WGVisorIdle.Bob,
        };
        design.Faces[Happy] = new WGVisorFace
        {
            Parts = new List<WGVisorPart> { new() { Shape = "WGVisorGlyphHeart", Pair = true, Color = Color.Lime } },
        };
        return design;
    }

    /// <summary>What a client draws on a visor: the marking, the player's own, and the sprite of that.</summary>
    private async Task<(bool Marking, bool Own, RSI? Rsi)> Look(NetEntity net)
    {
        var look = (false, false, (RSI?) null);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(net, out var uid), Is.True, "the client doesn't have the Protogen.");
            look = LookOf(uid!.Value);
        });
        return look;
    }

    private (bool Marking, bool Own, RSI? Rsi) LookOf(EntityUid uid)
    {
        var sprites = CEntMan.System<SpriteSystem>();
        var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
        Assert.That(sprites.TryGetLayer((uid, sprite), Marking, out var marking, false), Is.True);
        return sprites.TryGetLayer((uid, sprite), WGProtogenVisorSystem.GlowLayer, out var own, false)
            ? (marking!.Visible, own.Visible, own.RSI)
            : (marking!.Visible, false, null);
    }

    private static WGVisorPicture Draw(WGVisorDesign design, WGVisorMoodPrototype mood, WGVisorHeadPrototype head, IPrototypeManager prototypes, bool still)
    {
        var outline = prototypes.Index<WGVisorOutlinePrototype>(design.Outline);
        return WGVisorRaster.Draw(design, mood, WGVisorScreen.OnHead(design, head, outline), prototypes, still);
    }

    /// <summary>How many pixels of a facing are green, however dark.</summary>
    private static int CountGreen(WGVisorPicture picture, int frame, int facing)
    {
        var count = 0;
        for (var y = 0; y < picture.Size; y++)
        {
            for (var x = 0; x < picture.Size; x++)
            {
                var index = BodyRigRules.PixelIndex(picture.Size, facing, x, y);
                foreach (var sheet in new[] { picture.Lit[frame], picture.Glow[frame] })
                {
                    if (sheet[index + 3] > 0 && sheet[index + 1] > 60 && sheet[index] < 10)
                        count++;
                }
            }
        }

        return count;
    }

    private static int CountPixels(WGVisorPicture picture, int facing, WGVisorHeadPrototype head, out int outside)
    {
        var count = 0;
        outside = 0;
        for (var y = 0; y < WGVisorScreen.HeadSize; y++)
        {
            for (var x = 0; x < WGVisorScreen.HeadSize; x++)
            {
                var index = BodyRigRules.PixelIndex(WGVisorScreen.HeadSize, facing, x, y) + 3;
                if (picture.Lit[0][index] == 0 && picture.Glow[0][index] == 0)
                    continue;

                count++;
                var rows = facing == 0 ? head.Front : head.Side;
                var px = facing == 3 ? WGVisorScreen.HeadSize - 1 - x : x;
                if (!Enumerable.Range(-1, 3).Any(by => IsHead(rows, px + by, y) || IsHead(rows, px, y + by)))
                    outside++;
            }
        }

        return count;

        static bool IsHead(List<string> rows, int x, int y)
            => x >= 0 && y >= 0 && y / 2 < rows.Count && x / 2 < rows[y / 2].Length && rows[y / 2][x / 2] == '#';
    }

    private static IEnumerable<Control> Within(Control control)
    {
        return control.Children.SelectMany(child => Within(child).Prepend(child));
    }

    private static GUIBoundKeyEventArgs ClickArgs()
    {
        return new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, default, true, default, default);
    }

    private static void Press(BaseButton button)
    {
        var pressed = (Action<BaseButton.ButtonEventArgs>?) typeof(BaseButton)
            .GetField(nameof(BaseButton.OnPressed), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(button);
        pressed!.Invoke(new BaseButton.ButtonEventArgs(button, ClickArgs()));
    }

    private static void Toggle(BaseButton button, bool on)
    {
        button.Pressed = on;
        var toggled = (Action<BaseButton.ButtonToggledEventArgs>?) typeof(BaseButton)
            .GetField(nameof(BaseButton.OnToggled), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(button);
        toggled!.Invoke(new BaseButton.ButtonToggledEventArgs(on, button, ClickArgs()));
    }
}
