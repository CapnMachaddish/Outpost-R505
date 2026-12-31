using Content.Client._WG.BodyRig.UI;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The Check room: what is left to do on the body, how much of what a body may have it uses, and what it comes to in play.
public sealed partial class CharacterStudioWindow
{
    private readonly BodyRigStatsPanel _stats = new(false);
    private BoxContainer _tasks = default!;
    private RichTextLabel _summary = default!;
    private Control _summaryPanel = default!;

    private Control BuildCheckRoom()
    {
        _tasks = Column();
        _summary = new RichTextLabel { HorizontalExpand = true };
        _summaryPanel = Mark("used", Column(Heading("wg-studio-tool-used"), _summary));
        return Column(
            Mark("tasks", Column(Heading("wg-studio-tool-tasks"), _tasks)),
            _summaryPanel,
            Mark("stats", Column(Heading("wg-studio-tool-stats"), Note("wg-body-rig-stats-note"))),
            _stats);
    }

    private void FillStats()
    {
        if (_room != StudioRoom.Check)
            return;

        var body = _doc.Body;
        _stats.Show(body, Measures(body), _character?.Species, OrganStats());
    }

    private CharacterSizeMetrics Measures(BodyRigData? body)
    {
        var appearance = _character?.Appearance;
        var scale = CharacterScale.Clamp(appearance?.Width ?? 1f, appearance?.Height ?? 1f, CharacterFrame.For(body, appearance));
        return BodyRigSize.Preview(body, scale, _character?.Density ?? 1f);
    }
}