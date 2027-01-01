using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._WG.CharacterStudio;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Database;
using Content.Server.Station.Systems;
using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>Accounts on the server's list save and wear bodies with more animation. Others see them, and can do neither.</summary>
[TestOf(typeof(ServerBodyRigSystem))]
public sealed class BodyRigRaisedTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private ServerBodyRigSystem _server = default!;
    private ClientBodyRigSystem _client = default!;

    public override async Task Setup()
    {
        await base.Setup();
        _server = SEntMan.System<ServerBodyRigSystem>();
        _client = CEntMan.System<ClientBodyRigSystem>();
    }

    /// <summary>Puts the player's account on the list, or takes it off. A test's player is a guest, so it is said to have signed in.</summary>
    private async Task List(bool listed)
    {
        await Server.WaitPost(() =>
        {
            typeof(ServerBodyRigSystem).GetField("_loginOf", Private)!.SetValue(_server, (Func<ICommonSession, LoginType>) (_ => LoginType.LoggedIn));
            Server.CfgMan.SetCVar(BodyRigCVars.RaisedAccounts, listed ? ServerSession.UserId.UserId.ToString() : "");
        });
        await RunTicks(20);
    }

    [TearDown]
    public async Task Unlist()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(BodyRigCVars.RaisedAccounts, "");
            typeof(ServerBodyRigSystem).GetField("_loginOf", Private)!.SetValue(_server, (Func<ICommonSession, LoginType>) (session => session.AuthType));
        });
    }

    /// <summary>A human on the large canvas with a walk longer than ordinary bodies have.</summary>
    private async Task<BodyRigData> LongWalker(int frames = 12)
    {
        BodyRigData rig = default!;
        await Client.WaitPost(() => rig = _client.Template("Human", Sex.Male)!.Clone());
        rig.Parts[0].Name = Guid.NewGuid().ToString("N")[..8];
        var walk = new BodyRigAnimation();
        for (var i = 0; i < frames; i++)
        {
            var frame = new BodyRigFrame();
            frame.Ensure(1).Y[0] = i % 3;
            walk.Frames.Add(frame);
        }

        rig.Animations.Add(walk);
        // As it will be stored, so that its hash is known.
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default with { Raised = true }), Is.Null, "It is a good body.");
        return rig;
    }

    /// <summary>Saves a body as the client does, without the wait between two, and gives what the server answers.</summary>
    private async Task<BodyRigSaveResultEvent> Save(BodyRigData rig, int id = 0)
    {
        BodyRigSaveResultEvent answer = null;
        void Answered(BodyRigSaveResultEvent ev) => answer = ev;

        await Server.WaitPost(() => ((Dictionary<ICommonSession, TimeSpan>) typeof(ServerBodyRigSystem).GetField("_nextSave", Private)!.GetValue(_server)!).Clear());
        await Client.WaitPost(() =>
        {
            _client.SaveAnswered += Answered;
            _client.Save(id, "Walker", rig);
        });
        for (var i = 0; i < 200 && answer == null; i++)
        {
            await RunTicks(5);
        }

        await Client.WaitPost(() => _client.SaveAnswered -= Answered);
        Assert.That(answer, Is.Not.Null, "The server didn't answer.");
        return answer;
    }

    private async Task<T> Run<T>(Func<Task<T>> start)
    {
        Task<T> task = default!;
        await Server.WaitPost(() => task = start());
        for (var i = 0; i < 200 && !task.IsCompleted; i++)
        {
            await RunTicks(5);
        }

        return await task;
    }

    /// <summary>Whether a character made for the player, or for nobody, wears its custom body.</summary>
    private async Task<bool> Wears(string hash, bool forPlayer)
    {
        var fitted = false;
        await Run(() => _server.GetBody(hash));
        await Server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBodyRig(hash);
            var mob = SEntMan.System<StationSpawningSystem>().SpawnPlayerMob(MapData.GridCoords, null, profile, null, session: forPlayer ? ServerSession : null);
            fitted = _server.IsFitted(mob);
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(mob).BodyRig, Is.EqualTo(fitted ? hash : null), "What it looks like goes with its limbs.");
            SEntMan.DeleteEntity(mob);
        });
        return fitted;
    }

    [Test]
    public async Task OnlyListedAccountsGoOver()
    {
        var rig = await LongWalker();
        var hash = ServerBodyRigSystem.Hash(rig);
        var db = Server.ResolveDependency<IServerDbManager>();
        await List(false);
        Assert.That((await Save(rig)).Error, Is.EqualTo("wg-body-rig-error-frames"), "An ordinary account is refused.");

        // What the client thinks of itself changes nothing.
        await Client.WaitPost(() => typeof(ClientBodyRigSystem).GetField("_raised", Private)!.SetValue(_client, true));
        Assert.That(_client.Limits.Caps, Is.EqualTo(BodyRigCaps.Raised), "The client claims more.");
        Assert.That((await Save(rig)).Error, Is.EqualTo("wg-body-rig-error-frames"), "The server doesn't take its word.");
        await Client.WaitPost(() => typeof(ClientBodyRigSystem).GetField("_raised", Private)!.SetValue(_client, false));

        await List(true);
        Assert.That(_client.Limits.Raised, Is.True, "The client is told, for its studio.");
        var saved = await Save(rig);
        Assert.That(saved.Error, Is.Null, "A listed account is let.");
        Assert.That(saved.Entry!.Hash, Is.EqualTo(hash), "It is the body that was sent.");

        // Anybody gets it, and can read it.
        var data = await Run(() => _server.GetData(hash));
        Assert.That(BodyRigCodec.Decode(data, Content.Client._WG.BodyRig.BodyRigPixels.Read)?.Animations[0].Frames, Has.Count.EqualTo(12), "Every client reads it.");

        // It isn't shared, and an entry that is stops being so when it is saved over with it.
        await Client.WaitPost(() => _client.Publish(saved.Entry.Id, true));
        await RunTicks(60);
        Assert.That((await Entry(saved.Entry.Id)).PublishedAt, Is.Null, "It can't be shared.");
        var plain = await Save(await LongWalker(4));
        Assert.That(plain.Error, Is.Null, "An ordinary body is saved too.");
        await Client.WaitPost(() => _client.Publish(plain.Entry!.Id, true));
        await RunTicks(60);
        Assert.That((await Entry(plain.Entry!.Id)).PublishedAt, Is.Not.Null, "That one can be shared.");
        Assert.That((await Save(rig, plain.Entry.Id)).Error, Is.Null, "It is saved over.");
        Assert.That((await Entry(plain.Entry.Id)).PublishedAt, Is.Null, "It is shared no more.");

        // Only their own characters wear it.
        Assert.That(await Wears(hash, true), Is.True, "A listed account's character wears it.");
        Assert.That(await Wears(hash, false), Is.False, "Nobody else's does.");

        // Off the list, it stays saved and isn't worn, until the account is back.
        await List(false);
        Assert.That(_client.Limits.Raised, Is.False, "The client is told again.");
        Assert.That(await Wears(hash, true), Is.False, "It isn't worn.");
        Assert.That((await Entry(saved.Entry.Id)).BodyHash, Is.EqualTo(hash), "It is still in the library.");
        Assert.That(await db.GetBodyRigDataAsync(hash), Is.Not.Null, "It is still stored.");
        Assert.That((await Save(rig, saved.Entry.Id)).Error, Is.EqualTo("wg-body-rig-error-frames"), "It can't be saved again.");
        await List(true);
        Assert.That(await Wears(hash, true), Is.True, "Back on the list, it is worn again.");

        await db.DeleteBodyRigAsync(ServerSession.UserId, saved.Entry.Id);
        await db.DeleteBodyRigAsync(ServerSession.UserId, plain.Entry.Id);

        async Task<WolfgateBodyRigEntry> Entry(int id)
        {
            return (await db.GetBodyRigsAsync(ServerSession.UserId)).Single(row => row.Id == id);
        }
    }

    /// <summary>An entry that isn't there isn't shared: the database isn't asked, as one saved meanwhile would go unlooked at.</summary>
    [Test]
    public async Task MissingEntriesArentShared()
    {
        var field = typeof(ServerBodyRigSystem).GetField("_db", Private)!;
        var real = (IServerDbManager) field.GetValue(_server)!;
        var asked = DispatchProxy.Create<IServerDbManager, AskedDb>();
        ((AskedDb) (object) asked).Real = real;
        await Server.WaitPost(() => field.SetValue(_server, asked));
        try
        {
            await Client.WaitPost(() => _client.Publish(int.MaxValue, true));
            for (var i = 0; i < 40 && ((AskedDb) (object) asked).Names.Count == 0; i++)
            {
                await RunTicks(5);
            }

            await RunTicks(30);
        }
        finally
        {
            await Server.WaitPost(() => field.SetValue(_server, real));
        }

        Assert.That(((AskedDb) (object) asked).Names, Does.Contain(nameof(IServerDbManager.GetBodyRigsAsync)).And.Not.Contain(nameof(IServerDbManager.SetBodyRigPublishedAsync)), "It only looked for it.");
    }

    /// <summary>The database, noting what it is asked.</summary>
    [Robust.Shared.Analyzers.Virtual]
    public class AskedDb : DispatchProxy
    {
        public readonly List<string> Names = new();
        public IServerDbManager Real;

        protected override object Invoke(MethodInfo method, object[] arguments)
        {
            lock (Names)
            {
                Names.Add(method!.Name);
            }

            return method.Invoke(Real, arguments);
        }
    }

    /// <summary>
    /// A listed account's body has a button for each of its poses with a lower setting too, though it is no larger than others' may
    /// be; none with the setting off.
    /// </summary>
    [Test]
    public async Task LowerSettingsLeaveListedAccountsTheirPoses()
    {
        await List(true);
        var rig = await LongWalker(4);
        for (var i = 0; i < 2; i++)
        {
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = $"Pose {i}", Frames = { new BodyRigFrame() } });
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        var hash = ServerBodyRigSystem.Hash(rig);
        var before = Server.CfgMan.GetCVar(BodyRigCVars.MaxPoses);
        try
        {
            foreach (var (most, forPlayer, expected) in new[] { (1, true, 2), (1, false, 1), (0, true, 0) })
            {
                await Server.WaitAssertion(() =>
                {
                    Server.CfgMan.SetCVar(BodyRigCVars.MaxPoses, most);
                    var mob = SEntMan.SpawnAtPosition("MobHuman", MapData.GridCoords);
                    if (forPlayer)
                        _server.SetWearer(mob, ServerSession);

                    _server.FitLimbs(mob, hash, rig);
                    var poses = SEntMan.TryGetComponent<BodyRigPosesComponent>(mob, out var comp) ? comp.Poses.Count : 0;
                    Assert.That(poses, Is.EqualTo(expected), $"With at most {most}, for the listed player: {forPlayer}.");
                    SEntMan.DeleteEntity(mob);
                });
            }
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(BodyRigCVars.MaxPoses, before));
        }
    }

    /// <summary>
    /// A body is only for listed accounts by how much it moves. How large one may be is checked as it is saved, and a lower
    /// setting takes none off that was.
    /// </summary>
    [Test]
    public async Task LargeBodiesStayWearable()
    {
        await List(false);
        var rig = await LongWalker(4);
        var random = new Random(1);
        // Noise doesn't pack.
        foreach (var frame in rig.Animations[0].Frames)
        {
            var pixels = (byte[]) rig.Parts[1].Pixels.Clone();
            for (var i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] > 0)
                    (pixels[i], pixels[i + 1], pixels[i + 2]) = ((byte) random.Next(256), (byte) random.Next(256), (byte) random.Next(256));
            }

            frame.Ensure(1).Pixels = pixels;
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It moves no more than others.");
        var saved = await Save(rig);
        Assert.That(saved.Error, Is.Null, "It is saved.");
        var field = typeof(ServerBodyRigSystem).GetMethod("Decode", BindingFlags.Static | BindingFlags.NonPublic)!;
        var data = await Run(() => _server.GetData(saved.Entry!.Hash));
        // As if the setting had been larger when it was saved.
        var arguments = field.GetParameters().Length == 2 ? new object[] { data, data!.Length - 1 } : new object[] { data };
        Assert.That(((BodyRigData) field.Invoke(null, arguments))!.Raised, Is.False, "It is an ordinary body.");
        await Server.ResolveDependency<IServerDbManager>().DeleteBodyRigAsync(ServerSession.UserId, saved.Entry!.Id);
    }

    /// <summary>An admin's own character has its body in an outfit too, whoever is to play it.</summary>
    [Test]
    public async Task OutfitsAreForTheirPlayer()
    {
        await List(true);
        var rig = await LongWalker();
        var hash = ServerBodyRigSystem.Hash(rig);
        var saved = await Save(rig);
        Assert.That(saved.Error, Is.Null, "It is saved.");
        await Run(() => _server.GetBody(hash));
        var preferences = Server.ResolveDependency<Content.Server.Preferences.Managers.IServerPreferencesManager>();
        var slot = preferences.GetPreferences(ServerSession.UserId).SelectedCharacterIndex;
        var before = preferences.GetPreferences(ServerSession.UserId).SelectedCharacter;
        await Run(async () =>
        {
            await preferences.SetProfile(ServerSession.UserId, slot, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBodyRig(hash));
            return true;
        });
        await Server.WaitAssertion(() =>
        {
            var known = Humanoids();
            Server.ConsoleHost.ExecuteCommand(ServerSession, $"spawnoutfit {SEntMan.GetNetEntity(SPlayer)} PassengerGear false Own");
            var mob = Humanoids().Except(known).Single();
            Assert.That(_server.IsFitted(mob), Is.True, "It has the character's body.");
            SEntMan.DeleteEntity(mob);

            HashSet<EntityUid> Humanoids()
            {
                var found = new HashSet<EntityUid>();
                var query = SEntMan.AllEntityQueryEnumerator<HumanoidAppearanceComponent>();
                while (query.MoveNext(out var uid, out _))
                {
                    found.Add(uid);
                }

                return found;
            }
        });
        await Run(async () =>
        {
            await preferences.SetProfile(ServerSession.UserId, slot, before);
            return true;
        });
        await Server.ResolveDependency<IServerDbManager>().DeleteBodyRigAsync(ServerSession.UserId, saved.Entry!.Id);
    }

    /// <summary>A body is read off the client's main thread. One that is blocked meanwhile isn't shown once that is done.</summary>
    [Test]
    public async Task BlockedBodiesArentReadToTheEnd()
    {
        var kept = await LongWalker(4);
        var blocked = await LongWalker(4);
        var loaded = new List<string>();
        void Loaded(string hash) => loaded.Add(hash);
        var hashes = new[] { ServerBodyRigSystem.Hash(kept), ServerBodyRigSystem.Hash(blocked) };
        await Client.WaitPost(() =>
        {
            _client.BodyLoaded += Loaded;
            var asked = (Dictionary<string, TimeSpan>) typeof(ClientBodyRigSystem).GetField("_requested", Private)!.GetValue(_client)!;
            var answered = typeof(ClientBodyRigSystem).GetMethod("OnArt", Private)!;
            foreach (var (hash, rig) in new[] { (hashes[0], kept), (hashes[1], blocked) })
            {
                asked[hash] = TimeSpan.Zero;
                answered.Invoke(_client, new object[] { new BodyRigArtEvent(hash, BodyRigCodec.Encode(rig, true)) });
                Assert.That(_client.TryGetBody(hash, out _), Is.False, "It isn't read at once.");
            }

            answered.Invoke(_client, new object[] { new BodyRigArtEvent(hashes[1], null) });
        });
        for (var i = 0; i < 200 && loaded.Count == 0; i++)
        {
            await RunTicks(5);
        }

        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            _client.BodyLoaded -= Loaded;
            Assert.That(loaded, Is.EqualTo(new[] { hashes[0] }), "One came.");
            Assert.That(_client.TryGetBody(hashes[0], out _), Is.True, "It is here.");
            Assert.That(_client.IsMissing(hashes[1]), Is.True, "The other stays blocked.");
        });
    }

    /// <summary>A body with more loops than ordinary ones has an action for each, and others see it move.</summary>
    [Test]
    public async Task RaisedBodiesArePlayed()
    {
        var rig = await LongWalker(BodyRigCaps.Raised.Frames);
        var tail = StudioBody.Add(rig, 0, "Tail");
        rig.Parts[tail].Pixels = (byte[]) rig.Parts[0].Pixels.Clone();
        rig.Parts[tail].WearAll(BodyRigWear.None);
        for (var i = 0; i < BodyRigCaps.Raised.Loops; i++)
        {
            var loop = new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Part = tail, Name = $"Loop {i}", When = BodyRigWhen.Button };
            loop.Frames.Add(new BodyRigFrame());
            loop.Frames[0].Ensure(tail).X[0] = i;
            rig.Animations.Add(loop);
        }

        for (var i = 0; i < BodyRigCaps.Raised.Poses; i++)
        {
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = $"Pose {i}", Frames = { new BodyRigFrame() } });
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default with { Raised = true }), Is.Null, "It is within the raised limits.");
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => _client.Remember(hash, rig));
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
            _server.FitLimbs(SPlayer, hash, rig);
        });
        await RunTicks(20);
        var actions = SEntMan.GetComponent<BodyRigPosesComponent>(SPlayer).Actions;
        Assert.That(actions, Has.Count.EqualTo(BodyRigCaps.Raised.Poses + BodyRigCaps.Raised.Loops), "Each pose and loop has an action.");
        await Client.WaitAssertion(() =>
        {
            Assert.That(_client.TryGetWorn(CPlayer, out var variant), Is.True, "It is drawn.");
            Assert.That(variant!.Poses.Count(pose => pose.Trigger == BodyRigTrigger.Walk), Is.EqualTo(BodyRigCaps.Raised.Frames), "With all of its frames.");
        });
    }
}
