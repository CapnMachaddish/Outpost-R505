using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Shared.Database;

namespace Content.Server._WG.Boards;

/// <summary>Keeps the boards there are, and checks what staff want done against what a board offers.</summary>
public sealed partial class WGBoardSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;

    private const int LongestText = 300;

    private readonly List<(string Id, Func<WGBoard?> Draw, Func<WGBoardWish, Task<WGBoardAnswer>> Act)> _boards = new();

    /// <summary>Adds a board. Called once by the system it belongs to.</summary>
    /// <param name="draw">Gives the board as it is now, or null while there is none.</param>
    /// <param name="act">Does one of its actions, on the main thread.</param>
    public void Add(string id, Func<WGBoard?> draw, Func<WGBoardWish, Task<WGBoardAnswer>> act)
    {
        if (_boards.Exists(board => board.Id == id))
            throw new ArgumentException($"There is a board called {id} already.");

        _boards.Add((id, draw, act));
        _boards.Sort((one, other) => string.CompareOrdinal(one.Id, other.Id));
    }

    public List<WGBoard> Draw() => _boards.Select(board => board.Draw()).OfType<WGBoard>().ToList();

    /// <summary>Does what staff want done, or says why not.</summary>
    public async Task<WGBoardAnswer> Act(string actor, string board, string action, string row, IReadOnlyDictionary<string, string> values)
    {
        var (_, draw, act) = _boards.Find(one => one.Id == board);
        if (draw?.Invoke() is not { } shown || shown.Actions.Find(one => one.Id == action) is not { } wanted)
            return No("wg-board-unknown");
        if (wanted.OnRow && !shown.Tables.Exists(table => table.Rows.Exists(one => one.Id == row && one.Actions.Contains(action))))
            return No("wg-board-no-row");

        var given = new Dictionary<string, string>();
        foreach (var field in wanted.Fields)
        {
            var value = (values.GetValueOrDefault(field.Id) ?? "").Trim();
            if (value.Length == 0 && field.Optional)
                continue;
            if (!Fits(field, value))
                return new WGBoardAnswer(false, Loc.GetString("wg-board-bad-field", ("field", field.Name)));

            given[field.Id] = value;
        }

        var answer = await act(new WGBoardWish(actor, action, wanted.OnRow ? row : "", given));
        if (wanted.Looks || !answer.Ok && !answer.Changed)
            return answer;

        var said = string.Join(", ", given.Select(one => $"{one.Key} {one.Value}"));
        _adminLog.Add(LogType.AdminCommands, LogImpact.High, $"{actor} did {board} {action} {row} from the panel. {said} {answer.Says}");
        return answer with { Changed = true };
    }

    private static bool Fits(WGBoardField field, string value)
    {
        switch (field.Kind)
        {
            case WGBoardKind.Text:
                return value.Length is > 0 and <= LongestText;
            case WGBoardKind.Choice:
                return field.Choices.Exists(choice => choice.Value == value);
            case WGBoardKind.Whole when !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _):
                return false;
            default:
                return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
                       && !(number < field.Min) && !(number > field.Max);
        }
    }

    private WGBoardAnswer No(LocId why) => new(false, Loc.GetString(why));
}
