using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.PlanetCities;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden;

/// <summary>The plan of a hub in squares, without building it.</summary>
/// <param name="Squares">For each tile its place in <see cref="WGDenSystem.Squares"/>, row by row from the top left.</param>
public sealed record WGDenHubPicture(WGDenHub Hub, int Width, byte[] Squares);

/// <summary>What staff are shown of a hub: its name in words, and what one would look like.</summary>
public sealed partial class WGDenSystem
{
    /// <summary>What a square of a plan can be, and its colour.</summary>
    public static readonly IReadOnlyList<(string Name, string Colour)> Squares = new[]
    {
        ("open", "#8fae6b"), ("street", "#4b4f57"), ("wild", "#4f7d4a"), ("rim", "#35573b"), ("water", "#4a8fb5"), ("taken", "#9a8a72"), ("plot", "#e0b23c"),
        ("landmark", "#b3475a"), ("shop", "#d9863b"), ("home", "#c9b79c"), ("shut", "#77706a"), ("ruin", "#5d5047"), ("park", "#6fb267"), ("garden", "#a3c26a"),
        ("empty", "#a79f8f"), ("stone", "#8a5bd1"),
    };

    public string HubName(WGDenHub hub)
    {
        return Loc.GetString("wg-den-board-hub-name", ("form", Loc.GetString(_proto.Index(hub.Form).Name)), ("folk", FolkName(hub.Folk)), ("number", $"{hub.Number}"), ("season", $"{hub.Season}"));
    }

    public string FolkName(WGHubFolk folk) => Loc.GetString($"wg-den-board-folk-{folk.ToString().ToLowerInvariant()}");

    /// <summary>Draws the plan of a hub without building it. Null if that form can't be built.</summary>
    /// <param name="number">0 for any.</param>
    public async Task<WGDenHubPicture?> Preview(ProtoId<WGHubFormPrototype>? form, WGHubFolk? folk, int number)
    {
        if (form is { } wanted && Buildable().All(one => one.ID != wanted.Id) || _proto.Index(HubKind).Source is not WGDenHubSource source)
            return null;

        var hub = Describe(number > 0 ? number : _random.Next(1, int.MaxValue), form, folk);
        var kind = _proto.Index(hub.Form);
        var respect = _proto.Index(source.Anchor).Respect;
        var half = _shards.HalfSize(HubKind);
        var squares = await Task.Run(() => Paint(WGHubPlanner.Plan(WGHubPlanner.PlanCentre(hub.Season, half, new WGHubCentreSettings { Respect = respect }), kind, hub.Folk, hub.Number), respect));
        return new WGDenHubPicture(hub, half * 2, squares);
    }

    private static byte[] Paint(WGHubPlan plan, int respect)
    {
        var side = plan.Half * 2;
        var squares = new byte[side * side];
        for (var y = -plan.Half; y < plan.Half; y++)
        for (var x = -plan.Half; x < plan.Half; x++)
        {
            squares[At(x, y)] = x * x + y * y < respect * respect / 4 ? Square("stone") : Square(plan[x, y].ToString());
        }

        foreach (var lot in plan.Lots)
        {
            Fill(lot.Area, Square(lot.Use.ToString()));
        }

        foreach (var plot in plan.Centre.Plots)
        {
            Fill(plot, Square("plot"));
        }

        return squares;

        int At(int x, int y) => (plan.Half - 1 - y) * side + x + plan.Half;

        void Fill(Box2i area, byte square)
        {
            for (var y = area.Bottom; y < area.Top; y++)
            for (var x = area.Left; x < area.Right; x++)
            {
                if (plan.Contains(x, y))
                    squares[At(x, y)] = square;
            }
        }
    }

    private static byte Square(string name)
    {
        for (var i = 0; i < Squares.Count; i++)
        {
            if (string.Equals(Squares[i].Name, name, StringComparison.OrdinalIgnoreCase))
                return (byte) i;
        }

        throw new ArgumentException($"A plan has {name}, which has no colour.");
    }
}
