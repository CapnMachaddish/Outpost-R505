using System.Linq;
using Content.Client._WG.Traits.UI;
using Content.Shared._WG.Traits;
using Content.Shared.Traits;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

/// <summary>
/// Tells the player, once each time they open the creator, that a trait the saved character has is closed to its species
/// by now and has come off, and what that does to their trait points. Saving the character ends it.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    private readonly List<ProtoId<TraitPrototype>> _closedTraits = new();
    private int? _closedTraitSlot;
    private string _closedTraitName = string.Empty;
    private readonly HashSet<(int Slot, string Name)> _toldClosedTraits = new();
    private WGClosedTraitWindow? _closedTraitWindow;
    private BaseWindow? _noticeBeforeClosedTraits;

    private void InitializeClosedTraits()
    {
        // The lobby loads the character into the editor before the player opens it.
        OnVisibilityChanged += _ =>
        {
            if (VisibleInTree)
                ShowClosedTraits();
            else
                ForgetClosedTraits();
        };
    }

    /// <summary>The creator closed or went away with the lobby, the round or the connection: the next opening tells again.</summary>
    private void ForgetClosedTraits()
    {
        _toldClosedTraits.Clear();
        _closedTraitWindow?.Close();
    }

    /// <summary>Remembers which of the traits just taken off the saved character still had.</summary>
    private void NoteClosedTraits(List<ProtoId<TraitPrototype>> removed)
    {
        if (SavedProfile() is not { } saved)
            return;

        var closed = removed
            .Where(id => _prototypeManager.TryIndex(id, out var trait) && WGClosedTraits.Kept(trait, saved))
            .ToList();
        if (closed.Count == 0)
            return;

        _closedTraits.Clear();
        _closedTraits.AddRange(closed);
        _closedTraitSlot = CharacterSlot;
        _closedTraitName = saved.Name;
        ShowClosedTraits();
    }

    private void ShowClosedTraits()
    {
        if (_closedTraits.Count == 0 || Profile == null || !VisibleInTree || _noticeBeforeClosedTraits is { IsOpen: true })
            return;

        // Another notice about lost traits is up: this one comes when it is closed.
        _noticeBeforeClosedTraits = UserInterfaceManager.WindowRoot.Children.OfType<BaseWindow>()
            .FirstOrDefault(window => window.Name == WGClosedTraitWindow.NoticeName && window != _closedTraitWindow);
        if (_noticeBeforeClosedTraits != null)
        {
            _noticeBeforeClosedTraits.OnClose += AfterOtherNotice;
            return;
        }

        var closed = _closedTraits.ToList();
        _closedTraits.Clear();
        if (_closedTraitSlot is not { } slot || slot != CharacterSlot || !_toldClosedTraits.Add((slot, _closedTraitName)))
            return;

        _closedTraitWindow ??= new WGClosedTraitWindow();
        _closedTraitWindow.ShowFor(Profile, closed, _prototypeManager);
    }

    private void AfterOtherNotice()
    {
        if (_noticeBeforeClosedTraits is { } other)
            other.OnClose -= AfterOtherNotice;

        _noticeBeforeClosedTraits = null;
        ShowClosedTraits();
    }
}
