using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Humanoid;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Humanoid;

[TestFixture]
[TestOf(typeof(WolfgateSpeciesCard))]
public sealed class WolfgateSpeciesCardTest : GameTest
{
    // The settings go from 0.75 to 2, and a small window scales the interface down further.
    private static readonly float[] Scales = { 0.5f, 0.68f, 0.75f, 0.9f, 1f, 1.25f, 1.5f, 1.75f, 2f };

    /// <summary>
    /// Every playable race's text fits its card at every UI scale, and a card grows only for a text that needs it.
    /// All scales share one pair, and are set and put back in one go, so no other window is laid out in between.
    /// </summary>
    [Test]
    public async Task TextFits()
    {
        await Client.WaitAssertion(() =>
        {
            var root = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot;
            var previousScale = Client.CfgMan.GetCVar(CVars.DisplayUIScale);
            var previousAutoScale = Client.CfgMan.GetCVar(CVars.ResAutoScaleEnabled);
            var problems = new List<string>();
            try
            {
                // Otherwise the size of the window changes the scale. This comes first, as it resets the scale to 1.
                Client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, false);
                foreach (var scale in Scales)
                {
                    Client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
                    Check(root, scale, problems);
                }
            }
            finally
            {
                // The scale goes last: only its change works out the window's own scale again.
                Client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, previousAutoScale);
                Client.CfgMan.SetCVar(CVars.DisplayUIScale, previousScale);
            }

            Assert.That(problems, Is.Empty);
        });
    }

    private void Check(Control root, float scale, List<string> problems)
    {
        var species = CProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart).ToList();
        var tall = new List<string>();
        foreach (var race in species)
        {
            var card = new WolfgateSpeciesCard(race.ID, Loc.GetString(race.Name), WolfgateSpeciesPicker.Summary(race),
                new Control { SetSize = WolfgateSpeciesCard.PreviewBox }, true);
            root.AddChild(card);
            Assert.That(card.UIScale, Is.EqualTo(scale).Within(0.001f), "The test's window has another scale.");

            // As the picker's grid does: any height, then the height the card asked for.
            card.Measure(new Vector2(WolfgateSpeciesCard.CardWidth, float.PositiveInfinity));
            card.Arrange(UIBox2.FromDimensions(Vector2.Zero, card.DesiredSize));

            // Half a pixel of slack for rounding.
            var slack = 0.5f / scale;
            if (card.Size.Y < WolfgateSpeciesCard.CardHeight - slack)
                problems.Add($"{race.ID} at {scale}: the card is only {card.Size.Y} tall");
            if (card.Size.Y > WolfgateSpeciesCard.CardHeight + slack)
                tall.Add(race.ID);

            var summary = Descendants(card).OfType<RichTextLabel>().Single();
            var room = summary.Size;
            var bottom = summary.GlobalPosition.Y - card.GlobalPosition.Y + room.Y;
            summary.Measure(new Vector2(room.X, float.PositiveInfinity));
            if (summary.DesiredSize.Y > room.Y + slack || bottom > card.Size.Y + slack)
                problems.Add($"{race.ID} at {scale}: the text needs {summary.DesiredSize.Y}, has {room.Y} and ends at {bottom} of {card.Size.Y}");

            card.Orphan();
        }

        if (tall.Count > species.Count / 4)
            problems.Add($"Too many cards grew at {scale}, so raise CardHeight or shorten the texts: {string.Join(", ", tall)}");
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }
}
