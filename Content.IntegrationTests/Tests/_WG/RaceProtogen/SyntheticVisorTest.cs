#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._Mono.Company;
using Content.Client._WG.RaceProtogen;
using Content.Client._WG.RaceProtogen.UI;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Database;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Client.GameObjects;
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
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using ServerVisorSystem = Content.Server._WG.RaceProtogen.Visor.WGProtogenVisorSystem;

namespace Content.IntegrationTests.Tests._WG.RaceProtogen;

/// <summary>The visor of a synthetic body of a species that is flesh by nature: which characters have it, and what is seen of it.</summary>
[TestFixture]
[TestOf(typeof(WGBiotypeExtras))]
public sealed class SyntheticVisorTest : WolfmedGameTest
{
    private const string Happy = "WGVisorHappy";
    private static readonly string[] Machines = { "IPC", "Synth", "Protogen" };

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    /// <summary>Every species a player can pick has a visor on a synthetic body, and only the machine species have one on a body of flesh.</summary>
    [Test]
    public async Task EveryRaceHasAHeadForOne()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var species in Races())
                {
                    var visor = WGVisorCode.VisorOf(species, SProtoMan, SEntMan.ComponentFactory, WGBiotype.Synthetic);
                    Assert.That(visor, Is.Not.Null, $"a synthetic {species} has none. Add its head to gen_visor.py and synthetic_visors.yml.");
                    Assert.That(visor?.Head != null || visor?.Heads.Count > 0, $"{species} has no head for it.");
                    if (visor?.Head is { } head)
                        Assert.That(SProtoMan.HasIndex(head), $"{species}: no {head}.");

                    var flesh = WGVisorCode.VisorOf(species, SProtoMan, SEntMan.ComponentFactory, WGBiotype.Organic);
                    Assert.That(flesh != null, Is.EqualTo(Machines.Contains(species)), $"an organic {species}");
                }
            });
        });
    }

    /// <summary>A design is kept for a body that can show it, through the database too, and dropped once the character is flesh.</summary>
    [Test]
    public async Task OnlyASyntheticBodyKeepsIt()
    {
        var cfg = Server.ResolveDependency<IConfigurationManager>();
        var log = Server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        builder.UseSqlite(connection);
        var db = new ServerDbSqlite(() => builder.Options, true, cfg, true, log);
        var user = new NetUserId(Guid.NewGuid());
        var races = Races();
        await db.InitPrefsAsync(user, HumanoidCharacterProfile.DefaultWithSpecies("Human"));
        for (var i = 0; i < races.Count; i++)
        {
            await db.SaveCharacterSlotAsync(user, Character(races[i], WGBiotype.Synthetic), i);
        }

        var saved = (await db.GetPlayerPreferencesAsync(user))!.Characters;
        await Server.WaitAssertion(() =>
        {
            var session = Server.PlayerMan.Sessions.First();
            var collection = Server.ResolveDependency<IDependencyCollection>();
            Assert.Multiple(() =>
            {
                for (var i = 0; i < races.Count; i++)
                {
                    var loaded = (HumanoidCharacterProfile) saved[i];
                    loaded.EnsureValid(session, collection);
                    Assert.That((loaded.Species.Id, loaded.Biotype), Is.EqualTo((races[i], WGBiotype.Synthetic)));
                    Assert.That(loaded.Visor, Is.EqualTo(Design()), $"{races[i]} lost its visor.");

                    var flesh = loaded.WithBiotype(WGBiotype.Organic);
                    flesh.EnsureValid(session, collection);
                    Assert.That(flesh.Visor.Length > 0, Is.EqualTo(Machines.Contains(races[i])), $"an organic {races[i]}");
                }

                var plain = HumanoidCharacterProfile.DefaultWithSpecies("Vulpkanin").WithBiotype(WGBiotype.Synthetic);
                plain.EnsureValid(session, collection);
                Assert.That(plain.Visor, Is.Empty, "a synthetic Vulpkanin got one unasked.");
            });
        });
    }

    /// <summary>
    /// Every synthetic body has it on its head in the game. A body that is made flesh loses it and has its eyes back, and gets the visor
    /// again as a machine.
    /// </summary>
    [Test]
    public async Task EveryRaceWearsIt()
    {
        var map = await CreateTestMap();
        var bodies = new Dictionary<string, EntityUid>();
        await Server.WaitPost(() =>
        {
            foreach (var species in Races().Except(Machines))
            {
                bodies.Add(species, SEntMan.SpawnAttachedTo(SProtoMan.Index<SpeciesPrototype>(species).Prototype, map.GridCoords));
            }
        });

        foreach (var biotype in new[] { WGBiotype.Synthetic, WGBiotype.Organic, WGBiotype.Synthetic })
        {
            await Server.WaitPost(() =>
            {
                foreach (var (species, body) in bodies)
                {
                    // With the markings a new character of the species has.
                    Load(body, Character(species, biotype).WithCharacterAppearance(HumanoidCharacterAppearance.DefaultWithSpecies(species)));
                }
            });
            await RunSeconds(2);
            await Server.WaitAssertion(() =>
            {
                foreach (var (species, body) in bodies)
                {
                    Assert.That(SEntMan.HasComponent<WGProtogenVisorComponent>(body), Is.EqualTo(biotype == WGBiotype.Synthetic), $"{biotype} {species}");
                }
            });
            await AssertSeen(bodies, biotype == WGBiotype.Synthetic);
        }
    }

    /// <summary>It works as a Synth's: a wheel once there is one, a mood, and nothing through a gas mask.</summary>
    [Test]
    public async Task AVulpkaninHoldsAMood()
    {
        var map = await CreateTestMap();
        EntityUid body = default;
        NetEntity net = default;
        await Server.WaitAssertion(() =>
        {
            body = SEntMan.SpawnAttachedTo("MobVulpkanin", map.GridCoords);
            net = SEntMan.GetNetEntity(body);
            Load(body, HumanoidCharacterProfile.DefaultWithSpecies("Vulpkanin").WithBiotype(WGBiotype.Synthetic));
            var visor = Visor(body);
            Assert.That(visor.Comp.ActionEntity, Is.Null, "it got an action for a visor it doesn't have.");
            Assert.That(SEntMan.System<ServerVisorSystem>().TryHold(visor, Happy), Is.False);

            Load(body, Character("Vulpkanin", WGBiotype.Synthetic));
            Assert.That(SEntMan.System<ServerVisorSystem>().TryHold(visor, Happy), Is.True);
            Assert.That(visor.Comp.ActionEntity, Is.Not.Null, "there is no wheel of moods.");
        });
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Visor(body).Comp.Shown?.Id, Is.EqualTo(Happy));
            var mask = SEntMan.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(body, mask, "mask", silent: true, force: true), Is.True);
        });
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() => Assert.That(Visor(body).Comp.Shown, Is.Null, "a mood was sent through a gas mask."));
        await Client.WaitAssertion(() => Assert.That(Shows(CEntMan.GetEntity(net)), Is.False, "it shows through a gas mask."));
    }

    /// <summary>The tab comes and goes with the biotype and the species, off until it is ticked, and the preview follows it.</summary>
    [Test]
    public async Task TheCreatorFollowsTheBiotype()
    {
        await Client.WaitAssertion(() =>
        {
            var editor = NewEditor();
            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Vulpkanin"), null);
            Assert.That(Within(editor).OfType<WGVisorEditor>(), Is.Empty, "an organic Vulpkanin has a Visor tab.");

            Pick(editor, WGBiotype.Synthetic);
            var tab = Within(editor).OfType<WGVisorEditor>().Single();
            Assert.That(editor.Profile!.Visor, Is.Empty, "it got one unasked.");
            Assert.That(Shows(editor.PreviewDummy), Is.False);

            Toggle(Within(tab).OfType<CheckBox>().Single(box => box.Name == "OwnVisor"), true);
            Assert.That(editor.Profile!.Visor, Is.EqualTo(Design()), "it doesn't start as a Synth's.");

            Pick(editor, WGBiotype.Organic);
            Assert.That(Within(editor).OfType<WGVisorEditor>(), Is.Empty, "the tab stayed on a body of flesh.");
            Assert.That(Shows(editor.PreviewDummy), Is.False, "the preview kept the visor.");
            Pick(editor, WGBiotype.Synthetic);
            Assert.That(editor.Profile!.Visor, Is.EqualTo(Design()), "a look at the other biotype lost the visor.");
            Assert.That(Shows(editor.PreviewDummy), Is.True, "the preview doesn't wear it.");

            editor.SetProfile(Character("Human", WGBiotype.Organic), null);
            Assert.That(Within(editor).OfType<WGVisorEditor>(), Is.Empty, "the tab stayed for a Human.");
        });
    }

    /// <summary>The species a player can pick.</summary>
    private List<string> Races()
    {
        return SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart).Select(species => species.ID).Order().ToList();
    }

    /// <summary>What a Synth and every synthetic body start with, as it is saved.</summary>
    private string Design()
    {
        return WGVisorCode.Clean(WGVisorCode.VisorOf("Synth", SProtoMan, SEntMan.ComponentFactory)!.Start, SProtoMan);
    }

    private HumanoidCharacterProfile Character(string species, WGBiotype biotype)
    {
        return HumanoidCharacterProfile.DefaultWithSpecies(species).WithBiotype(biotype).WithVisor(Design());
    }

    private void Load(EntityUid body, HumanoidCharacterProfile profile)
    {
        SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(body, profile);
    }

    private Entity<WGProtogenVisorComponent> Visor(EntityUid body)
    {
        return (body, SEntMan.GetComponent<WGProtogenVisorComponent>(body));
    }

    /// <summary>Whether a client draws the visor on each of these, and the eyes only where it doesn't.</summary>
    private async Task AssertSeen(Dictionary<string, EntityUid> bodies, bool there)
    {
        var net = bodies.ToDictionary(body => body.Key, body => SEntMan.GetNetEntity(body.Value));
        await Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (species, id) in net)
                {
                    if (!CEntMan.TryGetEntity(id, out var uid))
                    {
                        Assert.Fail($"the client doesn't have the {species}.");
                        continue;
                    }

                    Assert.That(CEntMan.HasComponent<WGProtogenVisorComponent>(uid.Value), Is.EqualTo(there), species);
                    Assert.That(Shows(uid.Value), Is.EqualTo(there), $"{species}: the visor");
                    Assert.That(HasEyes(uid.Value), Is.EqualTo(!there), $"{species}: the eyes");
                }
            });
        });
    }

    private bool Shows(EntityUid uid)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
        return CEntMan.System<SpriteSystem>().TryGetLayer((uid, sprite), WGProtogenVisorSystem.GlowLayer, out var layer, false) && layer.Visible;
    }

    private bool HasEyes(EntityUid uid)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
        return CEntMan.System<SpriteSystem>().TryGetLayer((uid, sprite), HumanoidVisualLayers.Eyes, out var layer, false) && layer.Visible;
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

    private static IEnumerable<Control> Within(Control control)
    {
        return control.Children.SelectMany(child => Within(child).Prepend(child));
    }

    private static void Pick(HumanoidProfileEditor editor, WGBiotype biotype)
    {
        var button = editor.FindControl<BoxContainer>("BiotypeSwitch").Children.OfType<ContainerButton>().Single(box => box.Name == $"Biotype{biotype}");
        Raise(button, nameof(BaseButton.OnPressed), new BaseButton.ButtonEventArgs(button, ClickArgs()));
        Assert.That(editor.Profile!.Biotype, Is.EqualTo(biotype));
    }

    private static void Toggle(BaseButton button, bool on)
    {
        button.Pressed = on;
        Raise(button, nameof(BaseButton.OnToggled), new BaseButton.ButtonToggledEventArgs(on, button, ClickArgs()));
    }

    private static void Raise<T>(BaseButton button, string name, T args)
    {
        var handlers = (Action<T>?) typeof(BaseButton).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(button);
        handlers!.Invoke(args);
    }

    private static GUIBoundKeyEventArgs ClickArgs()
    {
        return new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, default, true, default, default);
    }
}
