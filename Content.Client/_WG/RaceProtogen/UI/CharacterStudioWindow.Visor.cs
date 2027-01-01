using System.Linq;
using Content.Client._WG.RaceProtogen;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Humanoid;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.CharacterStudio.UI;

// The visor of a custom body: which part it is, and the way from there to its faces.
public sealed partial class CharacterStudioWindow
{
    private CheckBox _visor = default!;
    private Button _editVisor = default!;

    /// <summary>The mood the dolls show, or null for none.</summary>
    private ProtoId<WGVisorMoodPrototype>? _visorMood;

    /// <summary>Raised when the dolls have caught up with the body, for what shows its visor elsewhere.</summary>
    public Action? OnBodyShown;

    /// <summary>The body the dolls wear, or null for the species' own.</summary>
    public BodyRigData? DollBody => _localBody;

    /// <summary>The visor of the character's body, or null for one without.</summary>
    private WGProtogenVisorComponent? SpeciesVisor =>
        _character == null ? null : WGVisorCode.VisorOf(_character, _proto, _entMan.ComponentFactory);

    /// <summary>What the species calls it, for the strings.</summary>
    private (string, object) VisorName => WGVisorHeads.Name(SpeciesVisor?.Kind ?? WGVisorKind.Visor);

    private Control BuildVisor()
    {
        // Its text is set with the part, as it goes by the species.
        _visor = new CheckBox { Name = "VisorPart" };
        _visor.OnToggled += args => EditBody(body => WGVisorParts.Set(body, _pick.Id, args.Pressed));
        _editVisor = TextButton("wg-visor-studio-edit",
            () => UserInterfaceManager.GetUIController<CharacterStudioUIController>().EditVisor?.Invoke(this));
        return Row(ToolRow("visor", _visor), ToolRow("visor-edit", _editVisor));
    }

    private void FillVisor(BodyRigPart part)
    {
        // One made by another species still says what the part is for.
        var name = VisorName;
        _visor.Visible = SpeciesVisor != null;
        _visor.Text = Loc.GetString("wg-visor-studio", name);
        _visor.Pressed = part.Visor;
        _editVisor.ToolTip = Loc.GetString("wg-visor-studio-edit-tooltip", name);
        Allow(_visor, Loc.GetString("wg-visor-studio-tooltip", name),
            WGVisorParts.CanBe(part) ? null : Loc.GetString("wg-visor-studio-reason-kind", name));
        _editVisor.Visible = _visor.Visible && part.Visor && !_released
                             && UserInterfaceManager.GetUIController<CharacterStudioUIController>().EditVisor != null;
    }

    /// <summary>
    /// Shows the dolls with the visor the character has now, in a mood. A studio that the creator left keeps the one its own
    /// character had.
    /// </summary>
    public void ShowVisor(ProtoId<WGVisorMoodPrototype>? mood)
    {
        if (_released)
            return;

        ReadCharacter();
        _visorMood = mood;
        foreach (var doll in _dolls.Concat(_outfitDolls).Append(_body))
        {
            DressVisor(doll);
        }
    }

    private void DressVisor(EntityUid? uid)
    {
        if (uid is not { } doll || !_entMan.TryGetComponent<HumanoidAppearanceComponent>(doll, out var humanoid))
            return;

        humanoid.Visor = _character?.Visor ?? string.Empty;
        _entMan.System<WGProtogenVisorSystem>().Preview(doll, _visorMood);
    }
}
