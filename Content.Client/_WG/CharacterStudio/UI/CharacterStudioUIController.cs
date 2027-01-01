using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Preferences;
using Robust.Client;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>Opens the character studio, one at a time, for everything in the character creator that leads to it.</summary>
public sealed partial class CharacterStudioUIController : UIController
{
    /// <summary>What was chosen last for the view of the body moving.</summary>
    public readonly StudioMovement Movement = new();

    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private CharacterStudioWindow? _studio;

    /// <summary>
    /// Takes the organs picked for the character being edited. The character creator sets it, as the studio is opened
    /// from several places that know nothing of organs.
    /// </summary>
    public Action<List<WGOrganPick>>? OrgansChanged;

    // WOLFGATE(RaceProtogen) START: set by the creator while its character has a visor
    /// <summary>Opens the editor for the faces of the visor beside a studio, or null when the character has none.</summary>
    public Action<CharacterStudioWindow>? EditVisor;
    // WOLFGATE END

    /// <summary>The studio open now, if any.</summary>
    public CharacterStudioWindow? Studio => _studio is { IsOpen: true } ? _studio : null;

    /// <summary>Whether the studio is open on a slot's character, and hasn't been left by the creator since.</summary>
    public bool IsOn(int? slot)
    {
        return slot != null && Studio is { Released: false } studio && studio.Slot == slot;
    }

    public override void Initialize()
    {
        base.Initialize();
        // Before the systems the studio saves through shut down.
        _client.PlayerLeaveServer += (_, _) => Studio?.Abandon();
    }

    /// <summary>
    /// Opens the studio on the character's body, or brings the one open to the front. One left open on another
    /// character asks about its edits first and stays, and null is returned.
    /// </summary>
    /// <param name="profile">The character being edited, as it is now.</param>
    /// <param name="wornChanged">Takes the character's new worn list when saving changes it.</param>
    /// <param name="bodyChanged">Takes the character's new custom body, or null for its species' own.</param>
    /// <param name="slot">The character slot what is new is offered to, or null for every character.</param>
    public CharacterStudioWindow? OpenBody(
        Func<HumanoidCharacterProfile?> profile,
        Action<List<CustomMarking>> wornChanged,
        Action<string?>? bodyChanged,
        int? slot = null)
    {
        if (Studio is { Released: true } left)
        {
            left.Close();
            if (left.IsOpen)
                return null;
        }

        if (Studio is { } open)
        {
            open.MoveToFront();
            return open;
        }

        var studio = new CharacterStudioWindow(profile, slot) { OnWornChanged = wornChanged, OnBodyChanged = bodyChanged };
        studio.OnOrgansChanged = organs => OrgansChanged?.Invoke(organs);
        studio.OnClose += () => _studio = null;
        _studio = studio;
        studio.OpenCentered();
        return studio;
    }

    /// <summary>
    /// Opens the studio on a marking. A studio already open on the character takes it in beside what is open there.
    /// False when <see cref="OpenBody"/> opens none.
    /// </summary>
    /// <param name="replacing">A worn marking with no library entry that the art comes from.</param>
    public bool OpenMarking(
        CustomMarkingEntry? entry,
        CustomMarkingArt art,
        string name,
        Func<HumanoidCharacterProfile?> profile,
        Action<List<CustomMarking>> wornChanged,
        Action<string?>? bodyChanged = null,
        CustomMarking? replacing = null,
        int? slot = null)
    {
        if (OpenBody(profile, wornChanged, bodyChanged, slot) is not { } studio)
            return false;

        studio.OpenMarking(entry, art, name, replacing);
        return true;
    }

    /// <summary>A character was deleted: the next one in its slot isn't asked for by what was answered for it.</summary>
    public void ForgetCharacter(int slot)
    {
        CharacterStudioWindow.WriteNotes(_cfg, CharacterStudioWindow.DraftName(_net, slot), new List<string>());
    }

    /// <summary>
    /// Closes the studio, asking first about unsaved edits. One left open by that question no longer belongs to the
    /// character it was opened for.
    /// </summary>
    public void Close()
    {
        Studio?.Close();
        Studio?.Release();
    }
}
