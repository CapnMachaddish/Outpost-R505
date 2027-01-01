#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Inspector;
using Content.Client._WG.PlayerPanel;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Inspector;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared._WG.Inspector;
using Content.Shared.Administration;
using Content.Shared.Administration.Logs;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Contraband;
using Content.Shared.Database;
using Content.Shared.Power.Components;
using Content.Shared.Tag;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.UnitTesting.Pool;
using WGInspectorSystem = Content.Server._WG.Inspector.WGInspectorSystem;
using ClientInspectorSystem = Content.Client._WG.Inspector.WGInspectorSystem;
using WGInspectorTextControl = Content.Client._WG.Inspector.Editors.WGInspectorTextControl;

namespace Content.IntegrationTests.Tests._WG.Inspector;

/// <summary>
/// The Inspector refuses what it can't read, asks for the flag on every request, logs and undoes what it changed, and
/// shows a card that only a class in another assembly declares.
/// </summary>
[TestFixture]
[TestOf(typeof(WGInspectorSystem))]
public sealed class WGInspectorTest
{
    private const string Thing = "WGInspectorTestThing";
    private const string Item = "WGInspectorTestItem";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Thing}
  components:
  - type: Battery
    maxCharge: 100
    startingCharge: 50
    pricePerJoule: 1
  - type: Tag
    tags:
    - AirAlarm
  - type: Contraband
    allowedDepartments:
    - Medical

- type: entity
  id: {Item}
  components:
  - type: Item
  - type: Physics
";

    private static readonly WGInspectorPath Price = new("Battery", nameof(BatteryComponent.PricePerJoule));
    private static readonly WGInspectorPath Departments = new("Contraband", nameof(ContrabandComponent.AllowedDepartments));

    /// <summary>Marked for View Variables as something to look at only.</summary>
    private static readonly WGInspectorPath Tags = new("Tag", nameof(TagComponent.Tags));

    /// <summary>Text that isn't a number, or not a real one, leaves the value alone and says why; a good one is written and undone.</summary>
    [Test]
    public async Task RefusedInputKeepsValueAndUndoRestores()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            var battery = entMan.GetComponent<BatteryComponent>(uid);
            foreach (var bad in new[] { "abc", "", "NaN", "Infinity", "1,5" })
            {
                var refused = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Price, Text = bad });
                Assert.Multiple(() =>
                {
                    Assert.That(refused.Ok, Is.False, $"\"{bad}\" was taken as a number.");
                    Assert.That(refused.Text, Is.Not.Empty);
                    Assert.That(battery.PricePerJoule, Is.EqualTo(1f));
                });
            }

            var none = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Price, Null = true });
            Assert.That(none.Ok, Is.False, "A plain number took no value.");

            var changed = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Price, Text = "2.5" });
            Assert.That(changed.Ok, Is.True, changed.Text);
            Assert.That(battery.PricePerJoule, Is.EqualTo(2.5f));

            var view = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = "Battery", OnlyDifferent = true })!;
            var row = view.Rows.Single(entry => entry.Path.Key == Price.Key);
            Assert.Multiple(() =>
            {
                Assert.That(row.Differs, Is.True, "The changed value should differ from the prototype.");
                Assert.That(row.Original.Text, Is.EqualTo("1"));
                Assert.That(view.Components.Single(component => component.Name == "Battery").Hit, Is.True);
                Assert.That(view.Components.Single(component => component.Name == "Tag").Hit, Is.False);
                Assert.That(view.History, Has.Count.EqualTo(1));
                Assert.That(view.Card, Is.Not.Null, "The battery should have its card.");
            });

            var undone = inspector.TryUndo(session, view.History[0].Id);
            Assert.That(undone.Ok, Is.True, undone.Text);
            Assert.That(battery.PricePerJoule, Is.EqualTo(1f));
            Assert.That(inspector.TryUndo(session, view.History[0].Id).Ok, Is.False, "The same change was undone twice.");

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Entries of a set are added and removed, checked against the prototypes there are, and put back.</summary>
    [Test]
    public async Task ListEntries()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            void Check(string entries)
            {
                Assert.That(Entries(inspector, session, net), Is.EqualTo(entries));
            }

            Check("Medical");
            var looked = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Tags, Op = WGInspectorOp.Add, Text = "AICoreElectronics" });
            Assert.That(looked.Ok, Is.False, "A list that is only there to look at was changed.");

            var unknown = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Departments, Op = WGInspectorOp.Add, Text = "WGNoSuchDepartment" });
            Assert.That(unknown.Ok, Is.False, "A department that doesn't exist was added.");
            Assert.That(unknown.Text, Does.Contain("WGNoSuchDepartment"), "It was refused for another reason.");

            var added = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Departments, Op = WGInspectorOp.Add, Text = "Security" });
            Assert.That(added.Ok, Is.True, added.Text);
            Check("Medical, Security");

            var entry = Departments.Below("=Medical");
            var stale = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = entry, Op = WGInspectorOp.Remove, Expected = "Security" });
            Assert.That(stale.Ok, Is.False, "An entry that reads differently by now was removed.");

            var removed = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = entry, Op = WGInspectorOp.Remove, Expected = "Medical" });
            Assert.That(removed.Ok, Is.True, removed.Text);
            Check("Security");

            Assert.That(inspector.TryUndo(session, inspector.LastChange(session)!.Value).Ok, Is.True);
            Assert.That(inspector.TryUndo(session, inspector.LastChange(session)!.Value).Ok, Is.True);
            Check("Medical");

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A transform is only looked at, malformed requests are refused, and an undo keeps what came after the change.</summary>
    [Test]
    public async Task GuardedAndMalformed()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            var parent = entMan.GetComponent<TransformComponent>(uid).ParentUid;
            var loop = new WGInspectorChangeRequest { Entity = net, Path = new WGInspectorPath("Transform", "_parent"), Text = net.ToString() };
            Assert.That(inspector.TryChange(session, loop).Ok, Is.False, "An entity was made its own parent.");
            Assert.That(entMan.GetComponent<TransformComponent>(uid).ParentUid, Is.EqualTo(parent));
            var view = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = "Transform" })!;
            Assert.That(view.Rows.Any(row => row.Editable), Is.False);

            Assert.That(inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = null! }).Ok, Is.False);
            var broken = new WGInspectorViewRequest { Entity = net, Component = "Tag", Search = null!, Open = null!, Pins = new List<WGInspectorPath> { null! } };
            Assert.That(inspector.View(session, broken)!.Rows, Is.Not.Empty);

            // An entry added after the change must survive its undo.
            var add = new WGInspectorChangeRequest { Entity = net, Path = Departments, Op = WGInspectorOp.Add, Text = "Security" };
            var added = inspector.TryChange(session, add);
            Assert.That(added.Ok, Is.True, added.Text);
            var first = inspector.LastChange(session)!.Value;
            add.Text = "Engineering";
            Assert.That(inspector.TryChange(session, add).Ok, Is.True);
            Assert.That(inspector.TryUndo(session, first).Ok, Is.False);
            Assert.That(Entries(inspector, session, net), Is.EqualTo("Engineering, Medical, Security"));

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With Debug alone an admin sees values and changes none; without a flag there is no answer at all.</summary>
    [Test]
    public async Task FlagsAreCheckedOnEveryRequest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, data) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            var battery = entMan.GetComponent<BatteryComponent>(uid);
            var change = new WGInspectorChangeRequest { Entity = net, Path = Price, Text = "7" };
            var card = new WGInspectorCardRequest { Entity = net, Component = "Battery", Action = "recharge" };
            var component = new WGInspectorComponentRequest { Entity = net, Component = "Tag" };
            var look = new WGInspectorViewRequest { Entity = net, Component = "Battery" };
            var many = new WGInspectorManyRequest { Entity = net, Path = Price };

            var flags = data.Flags;
            data.Flags = AdminFlags.Debug;
            var view = inspector.View(session, look);
            Assert.Multiple(() =>
            {
                Assert.That(view, Is.Not.Null);
                Assert.That(view!.CanChange, Is.False);
                Assert.That(view.Rows, Is.Not.Empty);
                Assert.That(view.Rows.All(row => !row.Editable && !row.CanAdd && !row.CanRemove), Is.True);
                Assert.That(inspector.TryChange(session, change).Ok, Is.False);
                Assert.That(inspector.TryCard(session, card).Ok, Is.False);
                Assert.That(inspector.TryChangeComponent(session, component).Ok, Is.False);
                Assert.That(inspector.Many(session, many), Is.Null);
            });

            data.Flags = AdminFlags.Admin;
            Assert.Multiple(() =>
            {
                Assert.That(inspector.View(session, look), Is.Null, "Someone without the flags was sent an entity.");
                Assert.That(inspector.TryChange(session, change), Is.EqualTo(new WGInspectorOutcome(false, string.Empty)));
                Assert.That(inspector.TryCard(session, card).Answer, Is.False);
                Assert.That(inspector.TryUndo(session, 1).Answer, Is.False);
            });

            data.Active = false;
            Assert.That(inspector.View(session, look), Is.Null, "A de-adminned viewer was sent an entity.");
            data.Active = true;
            data.Flags = flags;

            Assert.Multiple(() =>
            {
                Assert.That(battery.PricePerJoule, Is.EqualTo(1f));
                Assert.That(battery.CurrentCharge, Is.EqualTo(50f));
                Assert.That(entMan.HasComponent<TagComponent>(uid), Is.True);
            });

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>One value goes to every entity picked and to no other, over several ticks, and comes back in one step.</summary>
    [Test]
    public async Task ManyAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();
        var things = new List<EntityUid>();

        float[] Prices()
        {
            return things.Select(uid => entMan.GetComponent<BatteryComponent>(uid).PricePerJoule).ToArray();
        }

        await pair.Server.WaitAssertion(() =>
        {
            for (var i = 0; i < 50; i++)
            {
                things.Add(entMan.SpawnAttachedTo(Thing, map.GridCoords));
            }

            var net = entMan.GetNetEntity(things[0]);
            var many = inspector.Many(session, new WGInspectorManyRequest { Entity = net, Path = Price, Scope = WGInspectorScope.ShipPrototype })!;
            Assert.That(many.Total, Is.EqualTo(things.Count));

            // The last one isn't picked. An entity that was never listed is left out.
            var targets = things.Take(things.Count - 1).Select(uid => entMan.GetNetEntity(uid)).ToList();
            targets.Add(entMan.GetNetEntity(map.Grid.Owner));
            var request = new WGInspectorManyChangeRequest { Entity = net, Path = Price, Scope = WGInspectorScope.ShipPrototype, Text = "x", Targets = targets };
            Assert.That(inspector.TryChangeMany(session, request).Ok, Is.False, "A bad value was started on many entities.");

            request.Text = "3";
            var started = inspector.TryChangeMany(session, request);
            Assert.That(started.Ok, Is.True, started.Text);
            Assert.That(inspector.TryChangeMany(session, request).Ok, Is.False, "A second change started while one was being written.");
        });

        await pair.RunTicksSync(10);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(inspector.IsBusy(session), Is.False);
            Assert.That(Prices().Take(things.Count - 1), Is.All.EqualTo(3f));
            Assert.That(Prices()[^1], Is.EqualTo(1f));
            Assert.That(inspector.TryUndo(session, inspector.LastChange(session)!.Value).Ok, Is.True);
        });

        await pair.RunTicksSync(10);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Prices(), Is.All.EqualTo(1f));
            foreach (var uid in things)
            {
                entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A card declared here shows up and runs without the Inspector knowing of it, and a battery is charged by its system.</summary>
    [Test]
    public async Task Cards()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            var view = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = "Tag" })!;
            Assert.That(view.Card?.Lines.Single().Text, Is.EqualTo(WGInspectorTestCard.Line));

            var pressed = inspector.TryCard(session, new WGInspectorCardRequest { Entity = net, Component = "Tag", Action = "press" });
            Assert.That(pressed.Text, Is.EqualTo(WGInspectorTestCard.Pressed));
            var unknown = inspector.TryCard(session, new WGInspectorCardRequest { Entity = net, Component = "Tag", Action = "other" });
            Assert.That(unknown.Ok, Is.False, "A button the card doesn't have was pressed.");

            var battery = entMan.GetComponent<BatteryComponent>(uid);
            var tooMuch = inspector.TryCard(session, new WGInspectorCardRequest { Entity = net, Component = "Battery", Action = "set", Number = "101" });
            Assert.That(tooMuch.Ok, Is.False);
            var charged = inspector.TryCard(session, new WGInspectorCardRequest { Entity = net, Component = "Battery", Action = "recharge" });
            Assert.That(charged.Ok, Is.True, charged.Text);
            Assert.That(battery.CurrentCharge, Is.EqualTo(100f));
            Assert.That(inspector.TryUndo(session, inspector.LastChange(session)!.Value).Ok, Is.True);
            Assert.That(battery.CurrentCharge, Is.EqualTo(50f));

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A component is added and that is undone; one taken off comes back with the prototype's values.</summary>
    [Test]
    public async Task Components()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            Assert.That(inspector.TryChangeComponent(session, new WGInspectorComponentRequest { Entity = net, Component = "Transform" }).Ok, Is.False);

            Assert.That(inspector.TryChangeComponent(session, new WGInspectorComponentRequest { Entity = net, Component = "Battery" }).Ok, Is.True);
            Assert.That(entMan.HasComponent<BatteryComponent>(uid), Is.False);
            var view = inspector.View(session, new WGInspectorViewRequest { Entity = net })!;
            Assert.That(view.Components.Single(component => component.Name == "Battery").Origin, Is.EqualTo(WGInspectorOrigin.Missing));

            Assert.That(inspector.TryChangeComponent(session, new WGInspectorComponentRequest { Entity = net, Component = "Battery", Add = true }).Ok, Is.True);
            Assert.That(entMan.GetComponent<BatteryComponent>(uid).MaxCharge, Is.EqualTo(100f));
            Assert.That(inspector.TryUndo(session, inspector.LastChange(session)!.Value).Ok, Is.True);
            Assert.That(entMan.HasComponent<BatteryComponent>(uid), Is.False);

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Connections, sessions and addresses are left out wherever they stand.</summary>
    [Test]
    public void HiddenValues()
    {
        var members = new WGInspectorMembers();
        Assert.Multiple(() =>
        {
            Assert.That(members.IsHidden(typeof(ICommonSession)), Is.True);
            Assert.That(members.IsHidden(typeof(HashSet<ICommonSession>)), Is.True);
            Assert.That(members.IsHidden(typeof(Dictionary<string, System.Net.IPAddress[]>)), Is.True);
            Assert.That(members.IsHidden(typeof(Robust.Shared.Network.INetChannel)), Is.True);
            Assert.That(members.IsHidden(typeof(Robust.Shared.Configuration.IConfigurationManager)), Is.True);
            Assert.That(members.IsHidden(typeof(Robust.Shared.Network.NetUserId)), Is.False);
            Assert.That(members.IsHidden(typeof(List<string>)), Is.False);
            Assert.That(members.Of(typeof(ActorComponent)).Select(member => member.Name), Has.None.EqualTo(nameof(ActorComponent.PlayerSession)));
            Assert.That(WGInspectorMembers.IsAddress("203.0.113.7"), Is.True);
            Assert.That(WGInspectorMembers.IsAddress("2001:db8::1"), Is.True);
            Assert.That(WGInspectorMembers.IsAddress("Vera Holt: 12.5"), Is.False);
        });
    }

    /// <summary>A change is in the admin log with who, what, old and new.</summary>
    [Test]
    public async Task ChangeIsLogged()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            AdminLogsEnabled = true,
            DummyTicker = false,
            Connected = true,
        });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();
        var adminLog = pair.Server.ResolveDependency<IAdminLogManager>();
        EntityUid uid = default;
        await pair.Server.WaitAssertion(() =>
        {
            uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var request = new WGInspectorChangeRequest { Entity = entMan.GetNetEntity(uid), Path = Price, Text = "4.25" };
            Assert.That(inspector.TryChange(session, request).Ok, Is.True);
        });

        var found = new List<SharedAdminLog>();
        await PoolManager.WaitUntil(pair.Server, async () =>
        {
            var logs = await adminLog.CurrentRoundLogs(new LogFilter { Types = new HashSet<LogType> { LogType.WGInspector } });
            found = logs.Where(log => log.Message.Contains($"({uid}/n")).ToList();
            return found.Count > 0;
        });

        Assert.That(found, Has.Count.EqualTo(1));
        var message = found[0].Message;
        Assert.Multiple(() =>
        {
            Assert.That(message, Does.Contain(session.Name));
            Assert.That(message, Does.Contain("Battery.PricePerJoule"));
            Assert.That(message, Does.Contain("from \"1\" to \"4.25\""));
        });

        await pair.Server.WaitPost(() => entMan.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }

    /// <summary>The window fills itself, and a refresh leaves half-typed text alone until it is dropped or taken.</summary>
    [Test]
    public async Task WindowKeepsTypedText()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();
        EntityUid uid = default;
        NetEntity net = default;
        await pair.Server.WaitPost(() =>
        {
            uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            net = entMan.GetNetEntity(uid);
        });
        await pair.RunTicksSync(10);

        var system = pair.Client.System<ClientInspectorSystem>();
        await pair.Client.WaitPost(() => system.Open(net));
        await pair.RunTicksSync(10);
        await pair.Client.WaitPost(() => system.Window(net)!.Pick("Battery"));
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var window = system.Window(net)!;
            Assert.That(window.Rows.ContainsKey(Price.Key), Is.True);
            var editor = (WGInspectorTextControl) window.Rows[Price.Key].Editor!;
            Assert.That(editor.Field.Text, Is.EqualTo("1"));
            editor.Field.SetText("12", true);
            Assert.That(editor.Pending, Is.True);
        });

        await pair.Server.WaitAssertion(() =>
            Assert.That(inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Price, Text = "6" }).Ok, Is.True));
        await pair.Client.WaitPost(() => system.Window(net)!.Refresh());
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var row = system.Window(net)!.Rows[Price.Key];
            Assert.That(row.Row.Value.Text, Is.EqualTo("6"), "The refresh should have brought the new value.");
            Assert.That(((WGInspectorTextControl) row.Editor!).Field.Text, Is.EqualTo("12"));
            system.Window(net)!.Close();
            Assert.That(system.Window(net), Is.Null);
        });

        await pair.Server.WaitPost(() => entMan.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A search opens the first component it finds, a refresh after that doesn't move on, and what the engine keeps of every
    /// component isn't found by it but stands in a group of its own.
    /// </summary>
    [Test]
    public async Task SearchOpensItsFirstHit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();
        var (uid, net) = await SpawnThing(pair, entMan, map);
        var window = await OpenWindow(pair, net);

        await pair.Client.WaitPost(() =>
        {
            Assert.That(window.Picked, Is.Not.Null.And.Not.EqualTo("Contraband"), "Precondition: something else is open.");
            window.SearchField.SetText("AllowedDepartments", true);
            window.Refresh();
        });
        await pair.RunTicksSync(15);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(window.Picked, Is.EqualTo("Contraband"));
            Assert.That(window.Rows.Keys, Is.EqualTo(new[] { Departments.Key }));
            Assert.That(window.EngineRows, Is.Empty);
            window.Pick("Tag");
        });
        await pair.RunTicksSync(15);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(window.Picked, Is.EqualTo("Tag"), "A refresh went back to the first hit.");
            window.SearchField.SetText("WGNothingHasThis", true);
            window.Refresh();
        });
        await pair.RunTicksSync(15);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(window.Picked, Is.EqualTo("Tag"), "Nothing was found, so nothing else is opened.");
            window.Close();
        });

        await pair.Server.WaitAssertion(() =>
        {
            var view = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = "Battery", Search = "CreationTick" })!;
            Assert.That(view.Components.Any(component => component.Hit), Is.False, "Every component has the engine's fields.");
            var tick = view.Rows.Single(row => row.Name == "CreationTick");
            Assert.That(tick.Engine, Is.True);
            Assert.That(uint.TryParse(tick.Value.Text, out var number) && number > 0, Is.True, $"A tick reads as {tick.Value.Text}.");
            entMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The best match is opened: a whole name before a start and a part, and a component before a field. The list stays in order.</summary>
    [Test]
    public async Task SearchOpensTheBestMatch()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();
        EntityUid uid = default;
        NetEntity net = default;
        await pair.Server.WaitAssertion(() =>
        {
            uid = entMan.SpawnAttachedTo("AirlockCommand", map.GridCoords);
            net = entMan.GetNetEntity(uid);
            var door = inspector.View(session, new WGInspectorViewRequest { Entity = net, Search = "door" })!.Components;
            Assert.That(door.Select(component => component.Name), Is.Ordered.Using((System.Collections.IComparer) StringComparer.OrdinalIgnoreCase));
            Assert.That(door.Count(component => component.Hit), Is.GreaterThan(1), "Precondition: there is more than one to choose from.");
            Assert.That(door.Where(component => component.Hit).MinBy(component => component.Rank)!.Name, Is.EqualTo("Door"));
        });
        await pair.RunTicksSync(10);

        var window = await OpenWindow(pair, net);
        await pair.Client.WaitPost(() =>
        {
            window.SearchField.SetText("door", true);
            window.Refresh();
        });
        await pair.RunTicksSync(15);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(window.Picked, Is.EqualTo("Door"));
            window.Close();
        });

        Assert.Multiple(() =>
        {
            Assert.That(WGInspectorFormat.ComponentRank("Door", "door"), Is.LessThan(WGInspectorFormat.FieldRank("Door", "door")));
            Assert.That(WGInspectorFormat.FieldRank("Count", "count"), Is.LessThan(WGInspectorFormat.ComponentRank("CounterThing", "count")));
            Assert.That(WGInspectorFormat.ComponentRank("DoorBolt", "door"), Is.LessThan(WGInspectorFormat.ComponentRank("AutoDoor", "door")));
            Assert.That(WGInspectorFormat.ComponentRank("DoorBolt", "door bolt"), Is.EqualTo(WGInspectorFormat.ComponentRank("Door", "door")));
            Assert.That(WGInspectorFormat.ComponentRank("Tag", "door"), Is.EqualTo(WGInspectorFormat.NoRank));
        });
        await pair.Server.WaitPost(() => entMan.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }

    /// <summary>Names that don't fit end in an ellipsis and are whole in their tooltip, those that fit aren't cut, at every UI scale.</summary>
    [Test]
    public async Task CutNamesSayTheRestInTheirTooltip([Values(0.75f, 1f, 1.25f, 1.5f, 2f)] float scale)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var cfg = pair.Client.CfgMan;
        var oldScale = cfg.GetCVar(CVars.DisplayUIScale);
        var oldAuto = cfg.GetCVar(CVars.ResAutoScaleEnabled);
        await pair.Client.WaitPost(() =>
        {
            cfg.SetCVar(CVars.ResAutoScaleEnabled, false);
            cfg.SetCVar(CVars.DisplayUIScale, scale);
        });
        await pair.RunTicksSync(5);

        await pair.Client.WaitAssertion(() =>
        {
            var system = pair.Client.System<ClientInspectorSystem>();
            var window = new WGInspectorWindow(new NetEntity(1), system);
            window.OpenCentered();
            Assert.That(window.UIScale, Is.EqualTo(scale).Within(0.01f), "Precondition: the scale is set.");
            var longName = string.Concat(Enumerable.Repeat("VeryLongFieldName", 6));
            var view = new WGInspectorView { Entity = new NetEntity(1), Name = "Thing", CanChange = true, Component = "Test" };
            view.Components.Add(new WGInspectorComponentRow { Name = "Test" });
            foreach (var name in new[] { "Id", longName })
            {
                view.Rows.Add(new WGInspectorRow { Path = new WGInspectorPath("Test", name), Name = name, Type = "String", Value = new WGInspectorValue { Text = name } });
            }

            // The first answer opens the component, the second has its values.
            Answer(window, view);
            Answer(window, view);
            var size = new Vector2(1080, 700);
            for (var i = 0; i < 2; i++)
            {
                Invalidate(window);
                window.Measure(size);
                window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
            }

            var small = (WGPanelLabel) window.Rows[new WGInspectorPath("Test", "Id").Key].NameLabel;
            var large = (WGPanelLabel) window.Rows[new WGInspectorPath("Test", longName).Key].NameLabel;
            Assert.Multiple(() =>
            {
                Assert.That(small.IsCut, Is.False, "A name that fits was cut.");
                Assert.That(large.IsCut, Is.True, "A name that doesn't fit runs out of its column.");
                Assert.That(large.ToolTip, Does.StartWith(large.Text!));
                Assert.That(large.TooltipSupplier, Is.Not.Null, "The tooltip stands over the row above.");
            });
            window.Close();
        });

        await pair.Client.WaitPost(() =>
        {
            cfg.SetCVar(CVars.DisplayUIScale, oldScale);
            cfg.SetCVar(CVars.ResAutoScaleEnabled, oldAuto);
        });
        await pair.CleanReturnAsync();
        return;

        static void Invalidate(Control control)
        {
            control.InvalidateMeasure();
            foreach (var child in control.Children)
            {
                Invalidate(child);
            }
        }

        static void Answer(WGInspectorWindow window, WGInspectorView view)
        {
            view.Sequence = window.Sequence;
            window.Apply(view);
        }
    }

    /// <summary>Someone who may only look sees locked switches and one line at the top that says why.</summary>
    [Test]
    public async Task LookingOnlySaysSo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var system = pair.Client.System<ClientInspectorSystem>();
            var window = new WGInspectorWindow(new NetEntity(1), system);
            window.OpenCentered();
            var view = new WGInspectorView { Entity = new NetEntity(1), Name = "Thing", CanChange = false, Component = "Test" };
            view.Components.Add(new WGInspectorComponentRow { Name = "Test" });
            var on = new WGInspectorRow { Path = new WGInspectorPath("Test", "On"), Name = "On", Kind = WGInspectorKind.Bool, Value = new WGInspectorValue { Text = "true" } };
            var mode = new WGInspectorRow { Path = new WGInspectorPath("Test", "Mode"), Name = "Mode", Kind = WGInspectorKind.Enum, Options = new[] { "One", "Two" }, Value = new WGInspectorValue { Text = "Two" } };
            view.Rows.Add(on);
            view.Rows.Add(mode);
            for (var i = 0; i < 2; i++)
            {
                view.Sequence = window.Sequence;
                window.Apply(view);
            }

            Assert.That(window.Notice, Does.Contain("VarEdit"));
            Assert.That(window.Rows[on.Path.Key].Editor!.Locked, Is.True);
            Assert.That(window.Rows[mode.Path.Key].Editor!.Locked, Is.True);

            view.CanChange = on.Editable = mode.Editable = true;
            view.Sequence = window.Sequence;
            window.Apply(view);
            Assert.That(window.Notice, Is.Empty);
            Assert.That(window.Rows[on.Path.Key].Editor!.Locked, Is.False);
            Assert.That(window.Rows[mode.Path.Key].Editor!.Locked, Is.False);
            window.Close();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What was put into something can be taken out; a solution's own entity can't.</summary>
    [Test]
    public async Task TakeOutOnlyWhatWasPutIn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            var containers = entMan.System<SharedContainerSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.EnsureSolution(uid, "test", out _), Is.True);
            Assert.That(solutions.TryGetSolution(uid, "test", out var solution), Is.True);
            var item = entMan.SpawnAttachedTo(Item, map.GridCoords);
            Assert.That(containers.Insert(item, containers.EnsureContainer<Robust.Shared.Containers.Container>(uid, "pocket")), Is.True);

            var card = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = "ContainerContainer" })!.Card!;
            var put = card.Lines.Single(line => line.Link == entMan.GetNetEntity(item));
            var own = card.Lines.Single(line => line.Link == entMan.GetNetEntity(solution!.Value.Owner));
            Assert.That(put.Buttons.Select(button => button.Action), Is.EqualTo(new[] { "take" }));
            Assert.That(own.Buttons, Is.Empty);

            var forced = new WGInspectorCardRequest { Entity = net, Component = "ContainerContainer", Action = "take", Target = own.Link.ToString()! };
            Assert.That(inspector.TryCard(session, forced).Ok, Is.False, "A button that isn't offered was pressed.");
            entMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An entity that is gone opens no window and is named; the name of one that exists is listed once.</summary>
    [Test]
    public async Task GoneEntityOpensNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();
        var (uid, net) = await SpawnThing(pair, entMan, map);
        await pair.Server.WaitAssertion(() =>
        {
            var view = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = "MetaData" })!;
            Assert.That(view.Rows.Count(row => WGInspectorFormat.Words(row.Name) == "Entity Name"), Is.EqualTo(1));
            Assert.That(view.Rows.Single(row => row.Name == "EntityName").Editable, Is.True);
            entMan.DeleteEntity(uid);
        });
        await pair.RunTicksSync(10);

        var system = pair.Client.System<ClientInspectorSystem>();
        await pair.Client.WaitPost(() => system.Open(net));
        await pair.RunTicksSync(15);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(system.Window(net), Is.Null);
            Assert.That(system.Said, Does.Contain(net.ToString()));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A new name goes through the engine's system: it is one row, reaches the client, and is undone.</summary>
    [Test]
    public async Task RenameReachesTheClient()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();
        EntityUid uid = default;
        NetEntity net = default;
        await pair.Server.WaitPost(() =>
        {
            uid = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            net = entMan.GetNetEntity(uid);
            // The client is only sent what its player can see.
            pair.Server.PlayerMan.SetAttachedEntity(session, uid);
        });
        await pair.RunTicksSync(10);

        var path = new WGInspectorPath("MetaData", nameof(MetaDataComponent.EntityName));
        var old = string.Empty;
        await pair.Server.WaitAssertion(() =>
        {
            old = entMan.GetComponent<MetaDataComponent>(uid).EntityName;
            var changed = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = path, Text = "Vera Holt" });
            Assert.That(changed.Ok, Is.True, changed.Text);
            Assert.That(entMan.GetComponent<MetaDataComponent>(uid).EntityName, Is.EqualTo("Vera Holt"));
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
            Assert.That(pair.Client.EntMan.GetComponent<MetaDataComponent>(pair.Client.EntMan.GetEntity(net)).EntityName, Is.EqualTo("Vera Holt")));

        await pair.Server.WaitAssertion(() =>
        {
            var undone = inspector.TryUndo(session, inspector.LastChange(session)!.Value);
            Assert.That(undone.Ok, Is.True, undone.Text);
            Assert.That(entMan.GetComponent<MetaDataComponent>(uid).EntityName, Is.EqualTo(old));
            entMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A new window stands beside the last one where there is room, and inside the screen in any case.</summary>
    [Test]
    public void WindowsOpenBesideEachOther()
    {
        var size = new Vector2(1080, 700);
        var wide = new Vector2(2560, 1440);
        Assert.That(WGInspectorWindow.PlaceBeside(UIBox2.FromDimensions(new Vector2(100, 50), size), size, wide), Is.EqualTo(new Vector2(1188, 50)));
        Assert.That(WGInspectorWindow.PlaceBeside(UIBox2.FromDimensions(new Vector2(1300, 50), size), size, wide), Is.EqualTo(new Vector2(212, 50)));

        var small = new Vector2(1280, 720);
        var last = UIBox2.FromDimensions(new Vector2(100, 10), size);
        for (var i = 0; i < 20; i++)
        {
            var place = WGInspectorWindow.PlaceBeside(last, size, small);
            Assert.That(place, Is.Not.EqualTo(last.TopLeft), "It covers the last one.");
            Assert.That(place.X, Is.InRange(0, small.X - size.X));
            Assert.That(place.Y, Is.InRange(0, small.Y - size.Y));
            last = UIBox2.FromDimensions(place, size);
        }
    }

    private static async Task<(EntityUid Uid, NetEntity Net)> SpawnThing(TestPair pair, IEntityManager entMan, TestMapData map)
    {
        EntityUid uid = default;
        await pair.Server.WaitPost(() => uid = entMan.SpawnAttachedTo(Thing, map.GridCoords));
        await pair.RunTicksSync(10);
        return (uid, entMan.GetNetEntity(uid));
    }

    /// <summary>Opens the window on an entity as a member of staff does and waits for its values.</summary>
    private static async Task<WGInspectorWindow> OpenWindow(TestPair pair, NetEntity net)
    {
        var system = pair.Client.System<ClientInspectorSystem>();
        await pair.Client.WaitPost(() => system.Open(net));
        await pair.RunTicksSync(15);
        WGInspectorWindow? window = null;
        await pair.Client.WaitAssertion(() =>
        {
            window = system.Window(net);
            Assert.That(window?.IsOpen, Is.True, "The window didn't open.");
        });
        return window!;
    }

    /// <summary>What the list of departments reads as in the window.</summary>
    private static string? Entries(WGInspectorSystem inspector, ICommonSession session, NetEntity net)
    {
        var view = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = Departments.Component })!;
        return view.Rows.Single(row => row.Path.Key == Departments.Key).Value.Text;
    }

    /// <summary>Makes the pair's player a host and gives what the tests work with.</summary>
    private static async Task<(IEntityManager Entities, WGInspectorSystem Inspector, ICommonSession Session, AdminData Data)> Setup(TestPair pair)
    {
        var server = pair.Server;
        var admins = server.ResolveDependency<IAdminManager>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        AdminData data = default!;
        await server.WaitPost(() =>
        {
            if (!admins.IsAdmin(session))
                admins.PromoteHost(session);

            data = admins.GetAdminData(session)!;
        });
        await pair.RunTicksSync(5);
        return (server.EntMan, server.System<WGInspectorSystem>(), session, data);
    }
}

/// <summary>A card as another module would add one: a class, and nothing else.</summary>
public sealed partial class WGInspectorTestCard : WGInspectorCard
{
    public const string Line = "wg-inspector-test-line";
    public const string Pressed = "wg-inspector-test-pressed";

    public override string Component => "Tag";
    public override string Title => "wg-inspector-card-door";

    public override void Fill(EntityUid uid, List<WGInspectorCardLine> lines)
    {
        lines.Add(new WGInspectorCardLine
        {
            Text = Line,
            Buttons = { Button("press", string.Empty, "wg-inspector-card-door-open", "check") },
        });
    }

    public override WGInspectorCardOutcome Act(EntityUid uid, WGInspectorCardRequest request)
    {
        return new WGInspectorCardOutcome(true, Pressed);
    }
}
