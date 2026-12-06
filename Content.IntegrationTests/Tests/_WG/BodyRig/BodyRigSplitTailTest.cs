using System.Collections.Generic;
using System.Linq;
using Content.Client.Lobby;
using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>
/// A tail split for anatomy into a front and a back half is one part on a custom body, behind the body where the back
/// half is most of it (south) and over clothing elsewhere, as the species draws it.
/// </summary>
[TestOf(typeof(ClientBodyRigSystem))]
public sealed class BodyRigSplitTailTest
{
    private const string Species = "Moth";

    /// <summary>Its states end in _FRONT and _BEHIND, and the back half has art facing south only.</summary>
    private const string Tail = "MothWingsUnderwing";

    private static readonly BodyRigDepth[] Expected = { BodyRigDepth.Behind, BodyRigDepth.Front, BodyRigDepth.Front, BodyRigDepth.Front };

    [Test]
    public async Task SplitTailIsOnePart()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;
        var bodies = client.System<ClientBodyRigSystem>();
        var lobby = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();

        // Colours unlike the skin, so both colours of the tail are one part.
        var colours = new List<Color> { Color.Red, Color.Blue, Color.Red, Color.Blue };
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(Species);
        profile = profile.WithCharacterAppearance(profile.Appearance.WithMarkings(new List<Marking> { new(Tail, colours) }));

        EntityUid doll = default;
        await client.WaitPost(() => doll = lobby.LoadProfileEntity(profile, null, false));
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var name = BodyRigRules.CleanName(Loc.GetString($"marking-{Tail}"));
            var added = bodies.MakeMarking(doll, Tail, 10);
            var template = bodies.Template(Species, profile.Sex, doll);
            Assert.Multiple(() =>
            {
                Assert.That(added, Is.Not.Null, "The doll draws the tail.");
                Assert.That(added!.Loose.Parts, Has.Count.EqualTo(1), "Added as a species marking, the halves are one part.");
                Assert.That(added.Loose.Parts[0].Depth, Is.EqualTo(Expected));

                Assert.That(template, Is.Not.Null);
                var tails = template!.Parts.Where(part => part.Name == name).ToList();
                Assert.That(tails, Has.Count.EqualTo(1), "Made custom, the halves are one part.");
                Assert.That(tails[0].Depth, Is.EqualTo(Expected));
            });
        });

        await client.WaitPost(() => entMan.DeleteEntity(doll));
        await pair.CleanReturnAsync();
    }
}
