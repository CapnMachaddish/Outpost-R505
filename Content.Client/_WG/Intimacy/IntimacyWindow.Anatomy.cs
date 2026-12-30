using Content.Client._WG.Genitals.UI;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.Genitals.Systems;
using Robust.Client.Player;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Intimacy;

internal sealed partial class IntimacyWindow
{
    private readonly IEntityManager _entities;
    private readonly IPlayerManager _player;
    private readonly Dictionary<GenitalSlot, AnatomyOrganRow> _organRows = new();
    private readonly OptionButton _reveal = new() { Name = "AnatomyReveal", HorizontalExpand = true };
    private readonly Label _noOrgans = new() { Text = Loc.GetString("wg-anatomy-no-organs") };

    /// <summary>Use the owner's Anatomy controls and the same predictive requests in either panel.</summary>
    private void Anatomy()
    {
        Note("wg-intimacy-anatomy-hint");
        if (_organRows.Count == 0)
        {
            _reveal.AddItem(Loc.GetString("wg-anatomy-reveal-undergarments"), (int) GenitalRevealMode.UndergarmentRemoval);
            _reveal.AddItem(Loc.GetString("wg-anatomy-reveal-clothing"), (int) GenitalRevealMode.ClothingRemoval);
            _reveal.OnItemSelected += args =>
            {
                _reveal.SelectId(args.Id);
                _entities.RaisePredictiveEvent(new AnatomySetRevealModeRequestEvent((GenitalRevealMode) args.Id));
            };
            foreach (var slot in Enum.GetValues<GenitalSlot>())
            {
                if (slot == GenitalSlot.Womb)
                    continue;
                var row = new AnatomyOrganRow(slot) { Name = $"Exposure{slot}" };
                row.OnVisibilitySelected += (part, mode) =>
                    _entities.RaisePredictiveEvent(new AnatomySetVisibilityRequestEvent(part, mode));
                _organRows.Add(slot, row);
            }
        }

        // The list can be rebuilt after changing a visibility setting.
        _reveal.Orphan();
        var header = Row(8);
        header.AddChild(new Label { Text = Loc.GetString("wg-anatomy-reveal") });
        header.AddChild(_reveal);
        _body.AddChild(header);
        foreach (var row in _organRows.Values)
            _body.AddChild(row);
        _body.AddChild(_noOrgans);
        RefreshAnatomy();
    }

    private void RefreshAnatomy()
    {
        if (_organRows.Count == 0 || _player.LocalEntity is not { } body
            || !_entities.TryGetComponent<GenitalsComponent>(body, out var genitals))
            return;

        _reveal.SelectId((int) genitals.RevealMode);
        var system = _entities.System<GenitalCoverageSystem>();
        var coverage = system.GetCoverage((body, genitals, null));
        _noOrgans.Visible = true;
        foreach (var (slot, row) in _organRows)
        {
            row.Visible = genitals.HasExternalOrgan(slot);
            if (!row.Visible)
                continue;

            _noOrgans.Visible = false;
            var exposure = system.GetExposure((body, genitals), slot, coverage);
            var status = AnatomyWindow.Status(_entities, (body, genitals), slot, exposure);
            row.Update(Loc.GetString($"wg-genitals-{slot.ToString().ToLowerInvariant()}"), status, genitals.Visibility.Get(slot));
        }
    }
}
