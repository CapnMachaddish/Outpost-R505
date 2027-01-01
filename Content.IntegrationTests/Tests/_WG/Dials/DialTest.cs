#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Dials;
using Content.Server.Database;
using Content.Shared._WG.Dials;
using Content.Shared._WG.SideServer;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.IntegrationTests.Tests._WG.Dials;

/// <summary>A dial for the test, on a prototype as a feature would have it.</summary>
[Prototype("wgDialTest")]
public sealed partial class WGDialTestPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField, WGDial("test", Min = 0, Max = 10)]
    public float Weight = 1f;

    [DataField, WGDial("test", Choices = new[] { "calm", "strange" })]
    public string Tone = "calm";

    [DataField]
    public int Unmarked = 3;
}

/// <summary>Dials say what they are, take only what they may be, and what staff changed is kept, written down and undone.</summary>
[TestFixture]
public sealed class DialTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: wgDialTest
  id: WGDialTestOne
  weight: 2
- type: wgDialTest
  id: WGDialTestTwo
- type: wgDialTest
  id: WGDialTestWild
  weight: 50
";

    private const string Weight = "wgDialTest/WGDialTestOne/weight";
    private const string Tone = "wgDialTest/WGDialTestTwo/tone";
    private const string By = "the test";

    private static async Task<(TestPair Pair, WGDialSystem Dials)> Start()
    {
        var pair = await PoolManager.GetServerClient();
        var dials = pair.Server.System<WGDialSystem>();
        for (var i = 0; i < 200 && !dials.Loaded; i++)
        {
            await pair.RunTicksSync(5);
        }

        Assert.That(dials.Loaded, Is.True);
        return (pair, dials);
    }

    private static async Task<WGDialResult> Change(TestPair pair, WGDialSystem dials, params (string, string?)[] wanted)
    {
        return await Run(pair, () => dials.Change(wanted, By, "a note"));
    }

    private static async Task<T> Run<T>(TestPair pair, Func<Task<T>> work)
    {
        Task<T> task = default!;
        await pair.Server.WaitPost(() => task = work());
        for (var i = 0; i < 500 && !task.IsCompleted; i++)
        {
            await pair.RunTicksSync(1);
        }

        return await task;
    }

    /// <summary>The database outlives the test, so everything is set back.</summary>
    private static async Task Return(TestPair pair, WGDialSystem dials)
    {
        var turned = dials.Dials.Values.Where(dial => dial.Setting != null).Select(dial => (dial.Id, (string?) null)).ToArray();
        Assert.That((await Change(pair, dials, turned)).Ok, Is.True);
        await pair.CleanReturnAsync();
    }

    /// <summary>A dial staff can't read is no use to them, and only a server-only prototype may have one: clients keep their own copy.</summary>
    [Test]
    public async Task EveryDialSaysWhatItIs()
    {
        var (pair, dials) = await Start();
        await using var owned = pair;
        var loc = pair.Server.ResolveDependency<ILocalizationManager>();
        await pair.Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var dial in dials.Dials.Values.Where(dial => dial.About.Group != "test"))
                {
                    foreach (var key in new[] { dial.Key, $"{dial.Key}-help", $"group-{dial.About.Group}", $"effect-{dial.About.Effect}" })
                    {
                        Assert.That(loc.HasString($"wg-dial-{key}"), $"{dial.Id} needs the string wg-dial-{key}.");
                    }

                    Assert.That(dial.TryParse(dial.Default, out _, out var refusal), $"The default of {dial.Id} is outside of what it may be: {refusal}");
                }

                foreach (var kind in pair.Server.ProtoMan.EnumeratePrototypeKinds().Where(kind => kind.Assembly == typeof(WGDialAttribute).Assembly))
                {
                    Assert.That(kind.GetMembers().Where(member => member.IsDefined(typeof(WGDialAttribute), false)), Is.Empty,
                        $"{kind.Name} is known to clients, who would not hear of a change.");
                }
            });
        });
        Assert.That(dials.Dials, Contains.Key(WGSideServerCVars.WalletStart.Name));
        Assert.That(dials.Dials.Keys.Where(id => id.StartsWith("wgDialTest/")), Has.Exactly(6).Items);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChangesAreKeptWrittenDownAndUndone()
    {
        var (pair, dials) = await Start();
        await using var owned = pair;
        var server = pair.Server;
        var wallet = WGSideServerCVars.WalletStart;
        var one = server.ProtoMan.Index<WGDialTestPrototype>("WGDialTestOne");
        var standard = server.CfgMan.GetCVar(wallet);

        var result = await Change(pair, dials, (wallet.Name, "1200"), (Weight, "4.50"));
        Assert.Multiple(() =>
        {
            Assert.That(result.Ok, Is.True);
            Assert.That(result.Changes, Has.Count.EqualTo(2));
            Assert.That(server.CfgMan.GetCVar(wallet), Is.EqualTo(1200));
            Assert.That(one.Weight, Is.EqualTo(4.5f));
            Assert.That(dials.Dials[Weight].Default, Is.EqualTo("2"));
            Assert.That(dials.Dials[Weight].Setting?.Value, Is.EqualTo("4.5"));
        });

        // The same again is no change.
        Assert.That((await Change(pair, dials, (Weight, "4.5"))).Changes, Is.Empty);

        // As after a restart: the values are the files' again, and the database has the rest.
        await server.WaitPost(() =>
        {
            one.Weight = 2;
            server.CfgMan.SetCVar(wallet, standard);
        });
        await Run(pair, async () =>
        {
            await dials.Load();
            return true;
        });
        Assert.Multiple(() =>
        {
            Assert.That(server.CfgMan.GetCVar(wallet), Is.EqualTo(1200));
            Assert.That(one.Weight, Is.EqualTo(4.5f));
        });

        await Change(pair, dials, (Weight, "7"));
        var history = await Run(pair, () => dials.History(Weight, null, 10));
        Assert.Multiple(() =>
        {
            Assert.That(history.Take(2).Select(change => (change.OldValue, change.NewValue)), Is.EqualTo(new[] { ("4.5", "7"), ((string?) null, "4.5") }));
            Assert.That(history[0].ChangedBy, Is.EqualTo(By));
            Assert.That(history[0].Note, Is.EqualTo("a note"));
            Assert.That(history[0].ChangedAt, Is.EqualTo(DateTime.UtcNow).Within(5).Minutes);
        });
        Assert.That(await Run(pair, () => dials.History(Weight, history[0].Id, 1)), Has.Exactly(1).Matches<WolfgateDialChange>(change => change.Id == history[1].Id));

        // Undoing the first change goes back to what was before it, not before the last.
        Assert.That((await Run(pair, () => dials.Undo(history[1].Id, By)))?.Ok, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(one.Weight, Is.EqualTo(2f));
            Assert.That(dials.Dials[Weight].Setting, Is.Null);
        });
        Assert.That(await Run(pair, () => dials.Undo(int.MaxValue, By)), Is.Null);
        await Return(pair, dials);
        Assert.That(server.CfgMan.GetCVar(wallet), Is.EqualTo(standard));
    }

    /// <summary>A dial goes back to what it came with, though staff could not ask for that.</summary>
    [Test]
    public async Task ADefaultOutsideOfTheRangeComesBack()
    {
        var (pair, dials) = await Start();
        await using var owned = pair;
        const string wild = "wgDialTest/WGDialTestWild/weight";
        var prototype = pair.Server.ProtoMan.Index<WGDialTestPrototype>("WGDialTestWild");
        await Change(pair, dials, (wild, "3"));
        Assert.That(prototype.Weight, Is.EqualTo(3f));
        await Change(pair, dials, (wild, null));
        Assert.That(prototype.Weight, Is.EqualTo(50f));
        await Return(pair, dials);
    }

    /// <summary>What something else has changed since is put back when staff ask for the same once more.</summary>
    [Test]
    public async Task TheSameAgainPutsItBack()
    {
        var (pair, dials) = await Start();
        await using var owned = pair;
        var cfg = pair.Server.CfgMan;
        var wallet = WGSideServerCVars.WalletStart;
        var standard = cfg.GetCVar(wallet);
        await Change(pair, dials, (wallet.Name, "1200"));
        await pair.Server.WaitPost(() => cfg.SetCVar(wallet, 1400));
        var result = await Change(pair, dials, (wallet.Name, "1200"));
        Assert.Multiple(() =>
        {
            Assert.That(result.Again, Is.EqualTo(1));
            Assert.That(result.Changes, Is.Empty);
            Assert.That(cfg.GetCVar(wallet), Is.EqualTo(1200));
        });
        await Return(pair, dials);
        Assert.That(cfg.GetCVar(wallet), Is.EqualTo(standard));
    }

    /// <summary>A setting that an update no longer allows is not in force, but staff can see it and take it away.</summary>
    [Test]
    public async Task ASettingNoLongerAllowedCanBeReset()
    {
        var (pair, dials) = await Start();
        await using var owned = pair;
        var one = pair.Server.ProtoMan.Index<WGDialTestPrototype>("WGDialTestOne");
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var server = (await pair.Server.ResolveDependency<ServerDbEntryManager>().ServerEntity).Id;
        await Run(pair, async () =>
        {
            await db.SetDialsAsync(new[] { new WolfgateDialChange { ServerId = server, Dial = Weight, NewValue = "99", ChangedBy = By, ChangedAt = DateTime.UtcNow } });
            await dials.Load();
            return true;
        });
        Assert.That(one.Weight, Is.EqualTo(2f));
        Assert.That(dials.Dials[Weight].Setting?.Value, Is.EqualTo("99"));

        var result = await Change(pair, dials, (Weight, null));
        Assert.That(result.Changes.Select(change => (change.OldValue, change.NewValue)), Is.EqualTo(new[] { ("99", (string?) null) }));
        var kept = await Run(pair, () => db.GetDialsAsync(server));
        Assert.That(kept, Is.Empty);
        Assert.That(one.Weight, Is.EqualTo(2f));
        await Return(pair, dials);
    }

    /// <summary>A dial given twice is refused, whichever way round and whatever it is set to.</summary>
    [TestCase(null, "5")]
    [TestCase("5", null)]
    [TestCase("5", "5")]
    public async Task ADialGivenTwiceIsRefused(string? first, string? second)
    {
        var (pair, dials) = await Start();
        await using var owned = pair;
        var result = await Change(pair, dials, (Weight, first), (Weight, second));
        Assert.That(result.Refusals.Keys, Is.EquivalentTo(new[] { Weight }));
        Assert.That(dials.Dials[Weight].Setting, Is.Null);
        await Return(pair, dials);
    }

    /// <summary>One value that can't be stops the whole request, so a set of them never goes in halfway.</summary>
    [TestCase(Weight, "11")]
    [TestCase(Weight, "-1")]
    [TestCase(Weight, "NaN")]
    [TestCase(Weight, "a lot")]
    [TestCase(Tone, "angry")]
    [TestCase("wg.side.wallet_start", "1.5")]
    [TestCase("wgDialTest/WGDialTestOne/unmarked", "4")]
    [TestCase("no.such_dial", "1")]
    public async Task OneRefusalStopsAll(string dial, string value)
    {
        var (pair, dials) = await Start();
        await using var owned = pair;
        var result = await Change(pair, dials, ("wgDialTest/WGDialTestTwo/weight", "3"), (dial, value));
        Assert.Multiple(() =>
        {
            Assert.That(result.Refusals.Keys, Is.EquivalentTo(new[] { dial }));
            Assert.That(result.Changes, Is.Empty);
            Assert.That(dials.Dials.Values.Where(d => d.Setting != null), Is.Empty);
        });
        await Return(pair, dials);
    }

    /// <summary>A reload makes the prototypes anew. What staff set stays set, and the default is the file's.</summary>
    [Test]
    public async Task AReloadKeepsWhatStaffSet()
    {
        var (pair, dials) = await Start();
        await using var owned = pair;
        var server = pair.Server;
        await Change(pair, dials, (Tone, "Strange"), (Weight, "4.5"));
        try
        {
            await server.WaitPost(() => Upload(pair, "- type: wgDialTest\n  id: WGDialTestTwo\n  weight: 5\n"));
            var two = server.ProtoMan.Index<WGDialTestPrototype>("WGDialTestTwo");
            Assert.Multiple(() =>
            {
                Assert.That(two.Weight, Is.EqualTo(5f));
                Assert.That(two.Tone, Is.EqualTo("strange"));
                Assert.That(dials.Dials[Tone].Default, Is.EqualTo("calm"));
                Assert.That(dials.Dials["wgDialTest/WGDialTestTwo/weight"].Default, Is.EqualTo("5"));

                // The other one was not reloaded, so what staff set is not its default now.
                Assert.That(dials.Dials[Weight].Default, Is.EqualTo("2"));
                Assert.That(dials.Dials[Weight].Setting?.Value, Is.EqualTo("4.5"));
            });
        }
        finally
        {
            await server.WaitPost(() => Upload(pair, "- type: wgDialTest\n  id: WGDialTestTwo\n"));
        }

        await Return(pair, dials);
    }

    /// <summary>A prototype is taken out and comes back. What staff set on it is in force again, and can be reset for good.</summary>
    [Test]
    public async Task ADialThatComesBackIsStillSet()
    {
        var (pair, dials) = await Start();
        await using var owned = pair;
        var server = pair.Server;
        const string file = "- type: wgDialTest\n  id: WGDialTestThree\n  weight: 6\n";
        const string weight = "wgDialTest/WGDialTestThree/weight";
        void Remove()
        {
            server.ProtoMan.RemoveString(file);
            server.ProtoMan.ReloadPrototypes(new(), new() { [typeof(WGDialTestPrototype)] = new() { "WGDialTestThree" } });
        }

        await server.WaitPost(() => Upload(pair, file));
        try
        {
            await Change(pair, dials, (weight, "7.5"));
            await server.WaitPost(Remove);
            Assert.That(dials.Dials.Keys, Has.None.EqualTo(weight));

            await server.WaitPost(() => Upload(pair, file));
            Assert.That(server.ProtoMan.Index<WGDialTestPrototype>("WGDialTestThree").Weight, Is.EqualTo(7.5f));
            Assert.That(dials.Dials[weight].Default, Is.EqualTo("6"));

            Assert.That((await Change(pair, dials, (weight, null))).Changes, Has.Count.EqualTo(1));
            await server.WaitPost(Remove);
            await server.WaitPost(() => Upload(pair, file));
            Assert.That(server.ProtoMan.Index<WGDialTestPrototype>("WGDialTestThree").Weight, Is.EqualTo(6f));
        }
        finally
        {
            await server.WaitPost(Remove);
        }

        await Return(pair, dials);
    }

    private static void Upload(TestPair pair, string file)
    {
        var changed = new Dictionary<Type, HashSet<string>>();
        pair.Server.ProtoMan.LoadString(file, overwrite: true, changed);
        pair.Server.ProtoMan.ReloadPrototypes(changed);
    }
}
