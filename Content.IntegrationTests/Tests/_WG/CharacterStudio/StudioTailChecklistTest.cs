using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.CharacterStudio;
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

namespace Content.IntegrationTests.Tests._WG.CharacterStudio;

/// <summary>A tail in two layers, one behind the body and one in front, is only missing the views that neither draws.</summary>
[TestOf(typeof(StudioChecklist))]
public sealed class StudioTailChecklistTest
{
    private const string Species = "Skrell";

    /// <summary>One layer draws the front and the sides behind the body, the other the back in front of it.</summary>
    private const string Tail = "TailFox3";

    private const string NoArt = "wg-character-studio-task-empty";
    private const int North = 1;

    [Test]
    public async Task LayersOfATailCountTogether()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var bodies = client.System<ClientBodyRigSystem>();
        var lobby = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();

        var profile = HumanoidCharacterProfile.DefaultWithSpecies(Species);
        var colours = Enumerable.Repeat(Color.Red, client.ProtoMan.Index<MarkingPrototype>(Tail).Sprites.Count).ToList();
        profile = profile.WithCharacterAppearance(profile.Appearance.WithMarkings(new List<Marking> { new(Tail, colours) }));

        EntityUid doll = default;
        await client.WaitPost(() => doll = lobby.LoadProfileEntity(profile, null, false));
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var body = bodies.Template(Species, profile.Sex, doll)!;
            var name = BodyRigRules.CleanName(Loc.GetString($"marking-{Tail}"));
            var layers = Enumerable.Range(0, body.Parts.Count).Where(i => body.Parts[i].Name == name).ToList();
            Assert.That(layers, Has.Count.EqualTo(2), "The tail is two parts.");
            var back = layers.Single(i => StudioBody.Centre(body, i, North) != null);
            var front = layers.Single(i => i != back);

            StudioBody.SetKind(body, front, BodyRigKind.Tail);
            Assert.That(Missing(body), Is.Empty, "The other layer is still a decoration.");

            StudioBody.SetKind(body, back, BodyRigKind.Tail);
            Assert.That(Missing(body), Is.Empty, "Both layers are tails.");

            body.Parts[back].Name = "Tail Back";
            Assert.That(Missing(body), Is.Empty, "One of the layers was renamed.");

            // A view that no layer draws is still missing. An arm in two layers counts together too, but not with the other arm.
            StudioBody.Remove(body, back);
            var tail = body.Parts.FindIndex(p => p.Name == name);
            Assert.That(Missing(body), Is.EqualTo(new[] { ($"{NoArt}-north", tail) }));

            var arm = body.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm);
            var twin = StudioBody.Duplicate(body, arm, copied => copied);
            for (var y = 0; y < body.Canvas; y++)
            {
                for (var x = 0; x < body.Canvas; x++)
                {
                    body.Parts[twin].Pixels[BodyRigRules.PixelIndex(body.Canvas, North, x, y) + 3] = 0;
                }
            }

            Assert.That(Missing(body), Is.EqualTo(new[] { ($"{NoArt}-north", tail) }));
            body.Parts[twin].Name = "Other";
            StudioBody.SetSide(body, twin, body.Parts[twin].Side == BodyRigSide.Left ? BodyRigSide.Right : BodyRigSide.Left);
            StudioBody.Remove(body, body.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm && p.Side == body.Parts[twin].Side && p != body.Parts[twin]));
            Assert.That(Missing(body), Has.Some.Matches<(string Loc, int Part)>(task => task.Loc == $"{NoArt}-north" && body.Parts[task.Part].Name == "Other"));
        });

        await client.WaitPost(() => client.EntMan.DeleteEntity(doll));
        await pair.CleanReturnAsync();

        List<(string, int)> Missing(BodyRigData body)
        {
            return StudioChecklist.Of(body, bodies.Limits)
                .Where(task => task.Loc.StartsWith(NoArt))
                .Select(task => (task.Loc, task.Part))
                .ToList();
        }
    }
}
