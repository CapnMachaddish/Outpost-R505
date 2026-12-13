using System.Numerics;
using Content.Client._WG.BodyRig.UI;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// What the body comes to in play. On a screen with room for it the list is a column of its own, shown from the start;
// on a smaller one it takes the inspector's place until something is picked.
public sealed partial class CharacterStudioWindow
{
    private const float StatsWidth = 300;

    /// <summary>What the column adds to the window, with the gap before it.</summary>
    private static readonly Vector2 StatsRoom = new(StatsWidth + 6, 0);

    private readonly BodyRigStatsPanel _stats = new(false);
    private Control _statsCard = default!;
    private Button _statsButton = default!;

    /// <summary>The inspector, whose place the list takes if there is no room beside it.</summary>
    private Control _inspector = default!;

    private bool _statsBeside;

    /// <summary>The body last measured, and what it shows: a body is never changed in place.</summary>
    private (BodyRigData Body, int Shows)? _measured;

    private void InitializeStats(Vector2 screen)
    {
        _statsBeside = screen.X >= WantedSize.X + StatsRoom.X;
        _stats.Margin = new Thickness(0, 0, 8, 0);
        var list = Column(
            Heading("wg-body-rig-stats"),
            Note("wg-body-rig-stats-note"),
            new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { _stats } });
        _statsCard = Card(list);
        _statsCard.VerticalExpand = true;
        _statsCard.Visible = false;
        if (_statsBeside)
            _statsCard.SetWidth = StatsWidth;

        _statsButton = new Button
        {
            Text = Loc.GetString("wg-body-rig-stats"),
            ToolTip = Loc.GetString("wg-body-rig-stats-tooltip"),
            ToggleMode = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        };
        _statsButton.OnToggled += args => ShowStats(args.Pressed);
    }

    private void ShowStats(bool show)
    {
        _statsButton.Pressed = show;
        if (_statsCard.Visible == show)
            return;

        _statsCard.Visible = show;
        if (_statsBeside)
        {
            MinSize = show ? SmallestSize + StatsRoom : SmallestSize;
            SetSize = Vector2.Max(MinSize, show ? SetSize + StatsRoom : SetSize - StatsRoom);
        }
        else
        {
            _inspector.Visible = !show;
        }

        FillStats();
    }

    /// <summary>Gives the inspector its place back, for what was picked.</summary>
    private void MakeRoomForInspector()
    {
        if (!_statsBeside)
            ShowStats(false);
    }

    private void FillStats()
    {
        if (!_statsCard.Visible)
            return;

        var body = _doc.Body;
        _stats.Show(body, body != null ? Shows(body) : 0, _character?.Species);
    }

    /// <summary>How many pixels a body shows, counted once for each.</summary>
    private int Shows(BodyRigData body)
    {
        if (_measured is not { } measured || !ReferenceEquals(measured.Body, body))
            _measured = measured = (body, BodyRigSize.Silhouette(body));

        return measured.Shows;
    }
}
