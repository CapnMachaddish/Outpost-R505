#nullable enable
using System;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Newbie;
using Content.Server.Players.PlayTimeTracking;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Newbie;
using Content.Shared.Examine;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Shuttles.Systems;
using Content.Shared.StatusIcon;
using Content.Shared.Traits;
using NUnit.Framework;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Newbie;

/// <summary>
/// A new player's body and owned ship carry the newbie tag until they turn it off or pass the playtime threshold.
/// </summary>
[TestFixture]
[TestOf(typeof(WGNewbieTagSystem))]
public sealed class WGNewbieTagTest : GameTest
{
    private static readonly ProtoId<TraitPrototype> HereticProto = "Heretic";
    private static readonly ProtoId<TraitPrototype> BlindnessProto = "Blindness";
    private static readonly ProtoId<SsdIconPrototype> WGNewbieIconProto = "WGNewbieIcon";

    private EntityUid _body;
    private EntityUid _ship;

    /// <summary>Refreshes the tags at once and reports what the body and ship carry.</summary>
    private async Task<(bool Body, bool Ship)> Refresh()
    {
        var result = (false, false);
        await Server.WaitPost(() =>
        {
            SEntMan.System<WGNewbieTagSystem>().RefreshAll();
            result = (SEntMan.HasComponent<WGNewbieComponent>(_body), SEntMan.HasComponent<WGNewbieShipComponent>(_ship));
        });
        await RunTicksSync(5);
        return result;
    }

    private async Task SetShowTag(bool value)
    {
        await OverrideCVar(Side.Client, WGNewbieCVars.ShowTag, value);
        await RunTicksSync(5);
        var seen = !value;
        await Server.WaitPost(() => seen = Server.ResolveDependency<INetConfigurationManager>()
            .GetClientCVar(ServerSession!.Channel, WGNewbieCVars.ShowTag));
        Assert.That(seen, Is.EqualTo(value), "the server never got the client's setting, so the test proves nothing.");
    }

    [Test]
    public async Task TagFollowsPlaytimeAndOptOutTest()
    {
        Assert.That(ServerSession, Is.Not.Null, "This test needs a connected pair.");
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        var minds = SEntMan.System<SharedMindSystem>();
        _ship = map.Grid;

        await Server.WaitPost(() =>
        {
            var session = ServerSession!;
            minds.WipeMind(session.ContentData()?.Mind);
            _body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, _body);
            SEntMan.EnsureComponent<ShipOwnershipComponent>(_ship).OwnerUserId = session.UserId;
        });
        await RunTicksSync(30);
        Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(_body), "the player did not attach to its body.");

        // A fresh player is tagged on foot and on their ship, and the client sees the mark.
        var fresh = await Refresh();
        string examine = string.Empty, label = string.Empty;
        await Server.WaitPost(() =>
        {
            examine = SEntMan.System<ExamineSystemShared>().GetExamineText(_body, _body).ToMarkup();
            label = SEntMan.System<SharedShuttleSystem>().GetIFFLabel(_ship) ?? string.Empty;
        });
        var clientSees = false;
        var clientLabel = string.Empty;
        await Client.WaitPost(() =>
        {
            clientSees = CEntMan.HasComponent<WGNewbieComponent>(ToClientUid(_body));
            clientLabel = CEntMan.System<SharedShuttleSystem>().GetIFFLabel(ToClientUid(_ship)) ?? string.Empty;
        });

        Assert.Multiple(() =>
        {
            Assert.That(fresh.Body, Is.True, "a fresh player's body was not tagged.");
            Assert.That(fresh.Ship, Is.True, "a fresh player's ship was not tagged.");
            Assert.That(examine, Does.Contain("new around here"), "the examine line is missing.");
            Assert.That(label, Does.Contain("(L)"), "the ship's radar label has no newbie tag.");
            Assert.That(clientSees, Is.True, "the client never got the newbie component.");
            Assert.That(clientLabel, Does.Contain("(L)"), "the client's radar label has no newbie tag.");
        });

        // Turning the tag off removes it from both, and turning it back on restores it.
        await SetShowTag(false);
        var hidden = await Refresh();
        await SetShowTag(true);
        var shown = await Refresh();

        // A body the player leaves loses the tag.
        var left = false;
        await Server.WaitPost(() =>
        {
            minds.TransferTo(ServerSession!.ContentData()!.Mind!.Value, null);
            left = SEntMan.HasComponent<WGNewbieComponent>(_body);
        });
        await Server.WaitPost(() => minds.TransferTo(ServerSession!.ContentData()!.Mind!.Value, _body));
        await RunTicksSync(5);

        // Passing the threshold clears it.
        await Server.WaitPost(() => Server.ResolveDependency<PlayTimeTrackingManager>()
            .AddTimeToOverallPlaytime(ServerSession!, TimeSpan.FromHours(9)));
        var veteran = await Refresh();

        // The pooled session goes to later tests; give the hours back.
        await Server.WaitPost(() => Server.ResolveDependency<PlayTimeTrackingManager>()
            .AddTimeToOverallPlaytime(ServerSession!, -TimeSpan.FromHours(9)));

        Assert.Multiple(() =>
        {
            Assert.That(hidden, Is.EqualTo((false, false)), "the tag stayed after the player turned it off.");
            Assert.That(shown, Is.EqualTo((true, true)), "the tag did not come back when turned on again.");
            Assert.That(left, Is.False, "a body kept the tag after its player left it.");
            Assert.That(veteran, Is.EqualTo((false, false)), "a player past the threshold is still tagged.");
        });
    }

    /// <summary>Report 429: a ship a new player is flying is tagged even when someone else owns it, until they leave the helm.</summary>
    [Test]
    public async Task PilotedShipIsTaggedTest()
    {
        Assert.That(ServerSession, Is.Not.Null, "This test needs a connected pair.");
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        var minds = SEntMan.System<SharedMindSystem>();
        var consoles = SEntMan.System<ShuttleConsoleSystem>();
        _ship = map.Grid;
        EntityUid helm = default;

        await Server.WaitPost(() =>
        {
            var session = ServerSession!;
            minds.WipeMind(session.ContentData()?.Mind);
            _body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, _body);
            helm = SEntMan.SpawnAttachedTo("ComputerShuttle", map.GridCoords);
            // Someone else, offline and never tagged, owns the ship.
            SEntMan.EnsureComponent<ShipOwnershipComponent>(_ship).OwnerUserId = new NetUserId(Guid.NewGuid());
            SEntMan.EnsureComponent<PilotComponent>(_body);
        });
        await RunTicksSync(30);

        var idle = await Refresh();
        await Server.WaitPost(() => consoles.AddPilot(helm, _body, SEntMan.GetComponent<ShuttleConsoleComponent>(helm)));
        var flying = await Refresh();
        var clientLabel = string.Empty;
        await Client.WaitPost(() =>
            clientLabel = CEntMan.System<SharedShuttleSystem>().GetIFFLabel(ToClientUid(_ship)) ?? string.Empty);
        await Server.WaitPost(() => consoles.RemovePilot(_body));
        var landed = await Refresh();

        Assert.Multiple(() =>
        {
            Assert.That(idle.Ship, Is.False, "a veteran's ship nobody new flies was tagged.");
            Assert.That(flying.Ship, Is.True, "a ship a new player flies was not tagged.");
            Assert.That(clientLabel, Does.Contain("(L)"), "the client's radar label has no newbie tag.");
            Assert.That(landed.Ship, Is.False, "the ship kept the tag after its new pilot left the helm.");
        });
    }

    /// <summary>A tagged player can't take Heretic, which makes them a kill target; untagged players and other traits are unaffected.</summary>
    [Test]
    public async Task HereticBlockedForNewbiesTest()
    {
        Assert.That(ServerSession, Is.Not.Null, "This test needs a connected pair.");
        var newbie = SEntMan.System<WGNewbieTagSystem>();
        var heretic = Server.ProtoMan.Index<TraitPrototype>(HereticProto);
        var plain = Server.ProtoMan.Index<TraitPrototype>(BlindnessProto);

        // Far above any playtime the pooled session may have built up.
        await OverrideCVar(Side.Server, WGNewbieCVars.Hours, 100000f);
        bool tagged = false, blocked = false, plainBlocked = true;
        await Server.WaitPost(() =>
        {
            tagged = newbie.IsTagged(ServerSession!);
            blocked = newbie.TraitBlocked(heretic, ServerSession!);
            plainBlocked = newbie.TraitBlocked(plain, ServerSession!);
        });

        await OverrideCVar(Side.Server, WGNewbieCVars.Hours, 0f);
        var veteranBlocked = true;
        await Server.WaitPost(() => veteranBlocked = newbie.TraitBlocked(heretic, ServerSession!));

        Assert.Multiple(() =>
        {
            Assert.That(heretic.NewbieBlocked, Is.True, "Heretic is not marked as closed to new players.");
            Assert.That(tagged, Is.True, "the player was not tagged, so the test proves nothing.");
            Assert.That(blocked, Is.True, "a tagged player can still take Heretic.");
            Assert.That(plainBlocked, Is.False, "a trait with no newbie flag was blocked.");
            Assert.That(veteranBlocked, Is.False, "an untagged player was blocked from Heretic.");
        });
    }

    /// <summary>
    /// The mark is a Mod icon drawn before every other right-hand icon, so it sits above that column instead of
    /// taking a HUD slot and pushing the last job, security or health icon off the sprite.
    /// </summary>
    [Test]
    public async Task MarkTakesNoHudSlotTest()
    {
        await Server.WaitAssertion(() =>
        {
            var protos = Server.ProtoMan;
            var mark = protos.Index<SsdIconPrototype>(WGNewbieIconProto);
            Assert.That(mark.Layer, Is.EqualTo(StatusIconLayer.Mod), "the mark takes a slot in the icon column.");

            foreach (var kind in protos.EnumeratePrototypeKinds())
            {
                if (!typeof(StatusIconPrototype).IsAssignableFrom(kind))
                    continue;

                foreach (var proto in protos.EnumeratePrototypes(kind))
                {
                    if (proto is not StatusIconPrototype icon || icon == mark)
                        continue;

                    if (icon.Layer != StatusIconLayer.Base ||
                        icon.LocationPreference == StatusIconLocationPreference.Left)
                    {
                        continue;
                    }

                    Assert.That(icon.Priority, Is.GreaterThan(mark.Priority),
                        $"{icon.ID} draws before the mark, so the mark lands on top of it.");
                }
            }
        });
    }
}
