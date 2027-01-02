using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Boards;
using Content.Server._WG.PlanetCities;
using Content.Shared._WG.Wolfden;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfden.Boards;

/// <summary>The staff's page about the hub: what it is, what the next will look like, and what the stone is stirred by.</summary>
public sealed partial class WGDenHubBoardSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGBoardSystem _boards = default!;
    [Dependency] private WGDenSystem _den = default!;

    private const string Renew = "renew";
    private const string Preview = "preview";
    private const string Stir = "stir";
    private const string Calm = "calm";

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
        board.Facts.Add(new WGBoardFact(Loc.GetString("wg-den-board-hub-now"), _den.Hub is { } hub ? _den.HubName(hub) : Loc.GetString("wg-den-board-hub-none")));
        if (_den.Building is { } next)
            board.Facts.Add(new WGBoardFact(Loc.GetString("wg-den-board-hub-next"), _den.HubName(next)));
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
        var folks = Enum.GetValues<WGHubFolk>().Select(folk => new WGBoardChoice($"{folk}", _den.FolkName(folk))).ToList();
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
                new("strength", Loc.GetString("wg-den-board-strength"), WGBoardKind.Number) { Min = WGDenLimits.LeastStir, Max = WGDenLimits.MostStir, Default = "1" },
                new("minutes", Loc.GetString("wg-den-board-stir-minutes"), WGBoardKind.Number) { Min = 1, Max = WGDenLimits.LongestStir, Optional = true },
            },
        });
        board.Actions.Add(new WGBoardAction(Calm, Loc.GetString("wg-den-board-calm"), Loc.GetString("wg-den-board-calm-help")) { OnRow = true });
        return board;
    }

    private async Task<WGBoardAnswer> Act(WGBoardWish wish)
    {
        ProtoId<WGHubFormPrototype>? form = wish.Text("form") is { Length: > 0 } id ? id : null;
        WGHubFolk? folk = WGDenSystem.TryParseFolk(wish.Text("folk"), out var who) ? who : null;
        switch (wish.Action)
        {
            case Preview:
                return Plan(await _den.Preview(form, folk, wish.Whole("number")));
            case Renew:
                return _den.Renew(form, folk, wish.Whole("number"))
                    ? new WGBoardAnswer(true, Loc.GetString("wg-den-board-renewing", ("hub", _den.HubName(_den.Building!.Value))))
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

    private WGBoardAnswer Plan(WGDenHubPicture? picture)
    {
        if (picture == null)
            return new WGBoardAnswer(false, Loc.GetString("wg-board-unknown"));

        // A letter of the plan is the place in the list of colours.
        var cells = string.Concat(picture.Squares.Select(square => (char) ('a' + square)));
        var legend = WGDenSystem.Squares.Select((square, at) => new WGBoardColour($"{(char) ('a' + at)}", Loc.GetString($"wg-den-board-square-{square.Name}"), square.Colour))
            .Where(one => cells.Contains(one.Letter, StringComparison.Ordinal)).ToList();
        var hub = picture.Hub;
        return new WGBoardAnswer(true, Loc.GetString("wg-den-board-previewed", ("hub", _den.HubName(hub))))
        {
            Map = new WGBoardMap(picture.Width, cells, legend),
            Values = new Dictionary<string, string> { ["form"] = hub.Form.Id, ["folk"] = $"{hub.Folk}", ["number"] = $"{hub.Number}" },
        };
    }
}
