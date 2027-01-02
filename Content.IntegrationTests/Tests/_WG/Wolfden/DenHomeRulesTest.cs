#nullable enable
using System.Linq;
using Content.Server._WG.Wolfden.Homes;
using Content.Shared._WG.Wolfden.Homes;

namespace Content.IntegrationTests.Tests._WG.Wolfden;

/// <summary>Who may come into a home, and who may change what about it.</summary>
[TestFixture]
public sealed class DenHomeRulesTest
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Keeper = Guid.NewGuid();
    private static readonly Guid Member = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private static WGDenHome Home(WGDenDoor door = WGDenDoor.Closed) => new()
    {
        Owner = Owner, OwnerName = "Owner", Shared = true, Name = "The Mill", Door = door, Code = door == WGDenDoor.Code ? "ABC234" : "",
        Members = new() { [Keeper] = new("Keeper", WGDenRank.Keeper), [Member] = new("Member", WGDenRank.Member) },
    };

    [Test]
    public void TheDoorDecidesForStrangersOnly()
    {
        foreach (var door in Enum.GetValues<WGDenDoor>())
        {
            var home = Home(door);
            Assert.That(new[] { Owner, Keeper, Member }.All(who => WGDenHomeRules.MayEnter(home, who)), Is.True, $"{door}: whoever lives there gets in");
            Assert.That(WGDenHomeRules.MayEnter(home, Other), Is.EqualTo(door == WGDenDoor.Public), $"{door}");
            var invited = home with { Invited = new() { [Other] = "Other" } };
            Assert.That(WGDenHomeRules.MayEnter(invited, Other), Is.EqualTo(door != WGDenDoor.Closed), $"{door}: a closed door keeps out who was invited before");
        }
    }

    [Test]
    public void OnlyTheOwnerChangesTheHouse()
    {
        foreach (var who in new[] { Keeper, Member, Other })
        {
            Assert.That(WGDenHomeRules.Rename(Home(), who, "Mine"), Is.Null);
            Assert.That(WGDenHomeRules.SetDoor(Home(), who, WGDenDoor.Public, ""), Is.Null);
            Assert.That(WGDenHomeRules.SetRank(Home(), who, Member, WGDenRank.Keeper), Is.Null);
            Assert.That(WGDenHomeRules.HandOver(Home(), who, Member), Is.Null);
        }

        Assert.That(WGDenHomeRules.Rename(Home(), Owner, "  [b]A very long name for a house that goes on[/b]\n")?.Name, Is.EqualTo("bA very long name for a house th"));
        Assert.That(WGDenHomeRules.Rename(Home(), Owner, " \t "), Is.Null);
        var next = WGDenHomeRules.HandOver(Home(), Owner, Member)!;
        Assert.That(next.Owner, Is.EqualTo(Member));
        Assert.That(next.OwnerName, Is.EqualTo("Member"));
        Assert.That(next.Members[Owner], Is.EqualTo(new WGDenMember("Owner", WGDenRank.Keeper)));
        Assert.That(next.Members.ContainsKey(Member), Is.False);
        Assert.That(WGDenHomeRules.HandOver(Home(), Owner, Other), Is.Null, "the next owner has to live there");
    }

    [Test]
    public void KeepersLetPeopleIn()
    {
        var asked = WGDenHomeRules.Ask(Home(WGDenDoor.Requests), Other, "Other")!;
        Assert.That(WGDenHomeRules.Ask(asked, Other, "Other"), Is.Null, "once is enough");
        Assert.That(WGDenHomeRules.Ask(Home(), Other, "Other"), Is.Null, "nobody asks at a closed door");
        Assert.That(WGDenHomeRules.Accept(asked, Member, Other), Is.Null);
        Assert.That(WGDenHomeRules.Accept(asked, Other, Other), Is.Null, "nobody lets themselves in");
        var let = WGDenHomeRules.Accept(asked, Keeper, Other)!;
        Assert.That(let.Members[Other], Is.EqualTo(new WGDenMember("Other", WGDenRank.Member)));
        Assert.That(let.Asked, Is.Empty);
        Assert.That(WGDenHomeRules.Accept(asked with { Invited = new() { [Other] = "Other" } }, Keeper, Other)!.Invited, Is.Empty, "whoever lives there is no guest any more");
        Assert.That(WGDenHomeRules.Refuse(asked, Keeper, Other)!.Asked, Is.Empty);

        Assert.That(WGDenHomeRules.Remove(Home(), Keeper, Member)!.Members.ContainsKey(Member), Is.False);
        Assert.That(WGDenHomeRules.Remove(Home(), Keeper, Owner), Is.Null);
        var two = WGDenHomeRules.SetRank(Home(), Owner, Member, WGDenRank.Keeper)!;
        Assert.That(WGDenHomeRules.Remove(two, Keeper, Member), Is.Null, "a keeper doesn't send another away");
        Assert.That(WGDenHomeRules.Remove(two, Owner, Member), Is.Not.Null);
        Assert.That(WGDenHomeRules.Leave(Home(), Owner), Is.Null, "an owner hands it over first");
        Assert.That(WGDenHomeRules.Leave(Home(), Member)!.Members.ContainsKey(Member), Is.False);
    }

    [Test]
    public void ACodeOrAnInvitationIsNeededToJoin()
    {
        Assert.That(WGDenHomeRules.Join(Home(WGDenDoor.Code), Other, "Other", " abc234 ")!.Members.ContainsKey(Other), Is.True);
        Assert.That(WGDenHomeRules.Join(Home(WGDenDoor.Code), Other, "Other", "wrong"), Is.Null);
        Assert.That(WGDenHomeRules.Join(Home(WGDenDoor.Code), Other, "Other", null), Is.Null);
        foreach (var door in new[] { WGDenDoor.Closed, WGDenDoor.Requests, WGDenDoor.Public })
        {
            Assert.That(WGDenHomeRules.Join(Home(door), Other, "Other", ""), Is.Null, $"{door}: no code is no code");
        }

        var invited = WGDenHomeRules.Invite(Home(WGDenDoor.Invite), Keeper, Other, "Other")!;
        Assert.That(WGDenHomeRules.Join(invited, Other, "Other", null)!.Invited, Is.Empty);
        var changed = WGDenHomeRules.SetDoor(Home(WGDenDoor.Code), Owner, WGDenDoor.Invite, "NEW222")!;
        Assert.That(changed.Code, Is.Empty);
        Assert.That(WGDenHomeRules.Join(changed, Other, "Other", "ABC234"), Is.Null, "an old code opens nothing");

        var full = Home(WGDenDoor.Code) with { Members = Enumerable.Range(0, WGDenHomeRules.MostMembers - 1).ToDictionary(_ => Guid.NewGuid(), i => new WGDenMember($"{i}", WGDenRank.Member)) };
        Assert.That(WGDenHomeRules.Join(full, Other, "Other", "ABC234"), Is.Null, "it is full");
    }

    /// <summary>What is noted with the zone is read as it was written, and nonsense is nobody's home.</summary>
    [Test]
    public void ANoteIsReadAsItWasWritten()
    {
        var home = WGDenHomeRules.Invite(Home(WGDenDoor.Requests), Owner, Other, "Other")!;
        Assert.That(WGDenHome.Read(home.Write())!.Write(), Is.EqualTo(home.Write()));
        Assert.That(WGDenHome.Read(""), Is.Null);
        Assert.That(WGDenHome.Read("{not json"), Is.Null);
    }
}
