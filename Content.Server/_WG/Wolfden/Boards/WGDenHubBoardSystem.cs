using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.Server._WG.Boards;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.Shards;
using Content.Shared._WG.Wolfden;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfden.Boards;

/// <summary>The staff's page about the hub: what it is, what the next will look like, and what the stone is stirred by.</summary>
public sealed partial class WGDenHubBoardSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private WGBoardSystem _boards = default!;
    [Dependency] private WGDenSystem _den = default!;
    [Dependency] private WGShardSystem _shards = default!;

    private const string Renew = "renew";
    private const string Preview = "preview";
    private const string Stir = "stir";
    private const string Calm = "calm";

    /// <summary>A month.</summary>
    private const float MostMinutes = 60 * 24 * 31;

    /// <summary>What a square of the plan is, and its colour. A letter of the plan is the place in this list.</summary>
    private static readonly (string Name, string Colour)[] Squares =
    {
        ("open", "#8fae6b"), ("street", "#4b4f57"), ("wild", "#4f7d4a"), ("rim", "#35573b"), ("water", "#4a8fb5"), ("taken", "#9a8a72"), ("plot", "#e0b23c"),
        ("landmark", "#b3475a"), ("shop", "#d9863b"), ("home", "#c9b79c"), ("shut", "#77706a"), ("ruin", "#5d5047"), ("park", "#6fb267"), ("garden", "#a3c26a"),
        ("empty", "#a79f8f"), ("stone", "#8a5bd1"),
    };

    public override void Initialize()
    {
        base.Initialize();
        _boards.Add("den-1-hub", Draw, Act);
    }

    private WGBoard? Draw()
    {
        if (!_cfg.GetCVar(WGDenCVars.Enabled))
            return null;

        var board = new WGBoard("den-1-hub", Loc.GetString("wg-den-board-hub"), Loc.GetString("wg-den-board-hub-help"));
        board.Facts.Add(new WGBoardFact(Loc.GetString("wg-den-board-hub-now"), _den.Hub is { } hub ? Name(hub) : Loc.GetString("wg-den-board-hub-none")));
        if (_den.Building is { } next)
            board.Facts.Add(new WGBoardFact(Loc.GetString("wg-den-board-hub-next"), Name(next)));
        board.Facts.Add(new WGBoardFact(Loc.GetString("wg-den-board-mood"), Loc.GetString($"wg-den-board-mood-{_den.Mood.ToString().ToLowerInvariant()}")));
        board.Facts.Add(new WGBoardFact(Loc.GetString("wg-den-board-wear"), $"{_den.StoneWear:0}"));

        var causes = new WGBoardTable("causes", Loc.GetString("wg-den-board-causes"),
            new List<string> { Loc.GetString("wg-den-board-cause"), Loc.GetString("wg-den-board-strength"), Loc.GetString("wg-den-board-left") });
        foreach (var cause in _den.Causes.OrderBy(cause => cause.Name, StringComparer.Ordinal))
        {
            var left = cause.Until is { } until ? Loc.GetString("wg-den-board-minutes", ("minutes", $"{(until - _timing.CurTime).TotalMinutes:0}")) : Loc.GetString("wg-den-board-for-good");
            causes.Rows.Add(new WGBoardRow(cause.Name, new List<string> { cause.Name, $"{cause.Strength:0.##}", left }, new List<string> { Calm }));
        }

        board.Tables.Add(causes);

        var forms = _den.Buildable().Select(form => new WGBoardChoice(form.ID, Loc.GetString(form.Name))).ToList();
        var folks = Enum.GetValues<WGHubFolk>().Select(folk => new WGBoardChoice($"{folk}", FolkName(folk))).ToList();
        var fields = new List<WGBoardField>
        {
            new("form", Loc.GetString("wg-den-board-form"), WGBoardKind.Choice) { Choices = forms, Optional = true },
            new("folk", Loc.GetString("wg-den-board-folk"), WGBoardKind.Choice) { Choices = folks, Optional = true },
            new("number", Loc.GetString("wg-den-board-number"), WGBoardKind.Whole) { Min = 1, Max = int.MaxValue, Optional = true },
        };
        board.Actions.Add(new WGBoardAction(Preview, Loc.GetString("wg-den-board-preview"), Loc.GetString("wg-den-board-preview-help")) { Fields = fields, Looks = true });
        board.Actions.Add(new WGBoardAction(Renew, Loc.GetString("wg-den-board-renew"), Loc.GetString("wg-den-board-renew-help")) { Fields = fields, Warning = Loc.GetString("wg-den-board-renew-warning") });
        board.Actions.Add(new WGBoardAction(Stir, Loc.GetString("wg-den-board-stir"), Loc.GetString("wg-den-board-stir-help"))
        {
            Fields = new List<WGBoardField>
            {
                new("cause", Loc.GetString("wg-den-board-cause"), WGBoardKind.Text),
                new("strength", Loc.GetString("wg-den-board-strength"), WGBoardKind.Number) { Min = 0.1, Max = 10, Default = "1" },
                new("minutes", Loc.GetString("wg-den-board-stir-minutes"), WGBoardKind.Number) { Min = 1, Max = MostMinutes, Optional = true },
            },
        });
        board.Actions.Add(new WGBoardAction(Calm, Loc.GetString("wg-den-board-calm"), Loc.GetString("wg-den-board-calm-help")) { OnRow = true });
        return board;
    }

    private async Task<WGBoardAnswer> Act(WGBoardWish wish)
    {
        switch (wish.Action)
        {
            case Preview:
                return await Plan(Wanted(wish));
            case Renew:
                ProtoId<WGHubFormPrototype>? form = wish.Text("form") is { Length: > 0 } id ? id : null;
                WGHubFolk? folk = WGDenSystem.TryParseFolk(wish.Text("folk"), out var who) ? who : null;
                return _den.Renew(form, folk, wish.Whole("number"))
                    ? new WGBoardAnswer(true, Loc.GetString("wg-den-board-renewing", ("hub", Name(_den.Building!.Value))))
                    : new WGBoardAnswer(false, Loc.GetString("cmd-wgden-refused"));
            case Stir:
                _den.Stir(wish.Text("cause"), wish.Number("strength"), wish.Text("minutes").Length > 0 ? TimeSpan.FromMinutes(wish.Number("minutes")) : null);
                return new WGBoardAnswer(true, Loc.GetString("wg-den-board-stirred"));
            case Calm:
                return new WGBoardAnswer(_den.Calm(wish.Row), Loc.GetString("wg-den-board-calmed"));
            default:
                return new WGBoardAnswer(false, Loc.GetString("wg-board-unknown"));
        }
    }

    private WGDenHub Wanted(WGBoardWish wish)
    {
        var number = wish.Whole("number");
        ProtoId<WGHubFormPrototype>? form = wish.Text("form") is { Length: > 0 } id ? id : null;
        WGHubFolk? folk = WGDenSystem.TryParseFolk(wish.Text("folk"), out var who) ? who : null;
        return _den.Describe(number > 0 ? number : _random.Next(1, int.MaxValue), form, folk);
    }

    /// <summary>Draws the plan of a hub without building it.</summary>
    private async Task<WGBoardAnswer> Plan(WGDenHub hub)
    {
        var kind = _proto.Index(WGDenSystem.HubKind);
        if (kind.Source is not WGDenHubSource source)
            return new WGBoardAnswer(false, Loc.GetString("wg-board-unknown"));

        var form = _proto.Index(hub.Form);
        var respect = _proto.Index(source.Anchor).Respect;
        var half = _shards.HalfSize(WGDenSystem.HubKind);
        var cells = await Task.Run(() => Paint(WGHubPlanner.Plan(WGHubPlanner.PlanCentre(hub.Season, half, new WGHubCentreSettings { Respect = respect }), form, hub.Folk, hub.Number), respect));
        var legend = Squares.Select((square, at) => new WGBoardColour($"{(char) ('a' + at)}", Loc.GetString($"wg-den-board-square-{square.Name}"), square.Colour))
            .Where(one => cells.Contains(one.Letter, StringComparison.Ordinal)).ToList();
        return new WGBoardAnswer(true, Loc.GetString("wg-den-board-previewed", ("hub", Name(hub))))
        {
            Map = new WGBoardMap(half * 2, cells, legend),
            Values = new Dictionary<string, string> { ["form"] = hub.Form.Id, ["folk"] = $"{hub.Folk}", ["number"] = $"{hub.Number}" },
        };
    }

    /// <summary>A letter for each tile of a plan, from the top left.</summary>
    public static string Paint(WGHubPlan plan, int respect)
    {
        var side = plan.Half * 2;
        var squares = new int[side * side];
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

        var text = new StringBuilder(squares.Length);
        foreach (var square in squares)
        {
            text.Append((char) ('a' + square));
        }

        return text.ToString();

        int At(int x, int y) => (plan.Half - 1 - y) * side + x + plan.Half;

        void Fill(Box2i area, int square)
        {
            for (var y = area.Bottom; y < area.Top; y++)
            for (var x = area.Left; x < area.Right; x++)
            {
                if (plan.Contains(x, y))
                    squares[At(x, y)] = square;
            }
        }
    }

    private static int Square(string name) => Array.FindIndex(Squares, square => string.Equals(square.Name, name, StringComparison.OrdinalIgnoreCase));

    private string Name(WGDenHub hub) => Loc.GetString("wg-den-board-hub-name", ("form", Loc.GetString(_proto.Index(hub.Form).Name)), ("folk", FolkName(hub.Folk)), ("number", $"{hub.Number}"), ("season", $"{hub.Season}"));

    private string FolkName(WGHubFolk folk) => Loc.GetString($"wg-den-board-folk-{folk.ToString().ToLowerInvariant()}");
}
