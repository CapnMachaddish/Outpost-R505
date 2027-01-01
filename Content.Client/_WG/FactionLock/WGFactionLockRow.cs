using System.Linq;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._Mono.Company;
using Content.Shared._WG.FactionLock;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.FactionLock;

/// <summary>One character in the faction lock panel: who it is, its lock, and the buttons that change it.</summary>
public sealed class WGFactionLockRow : PanelContainer
{
    private const float DropdownWidth = 190;

    private readonly IPrototypeManager _proto;
    private readonly List<string> _factions;
    private readonly Label _tag = new() { StyleClasses = { StyleBase.StyleClassLabelSubText } };
    private readonly RichTextLabel _about = WGFactionLockWindow.Note();
    private readonly Label _lock = new() { HorizontalExpand = true, ClipText = true };
    private readonly RichTextLabel _allies = WGFactionLockWindow.Note();
    private readonly WrapContainer _tools = new() { SeparationOverride = 4, CrossSeparationOverride = 4, HorizontalExpand = true };

    /// <summary>The faction to lock to.</summary>
    public readonly OptionButton Choice = new() { MinWidth = DropdownWidth };

    /// <summary>Locks a character that has no lock, at once.</summary>
    public readonly Button Set = new() { Text = Loc.GetString("wg-faction-lock-panel-set") };

    /// <summary>Changes the lock a character has. Asks first.</summary>
    public readonly ConfirmButton Replace = new() { Text = Loc.GetString("wg-faction-lock-panel-set") };

    /// <summary>Clears the lock. Asks first.</summary>
    public readonly ConfirmButton Clear = new() { Text = Loc.GetString("wg-faction-lock-panel-clear") };

    public WGFactionLockCharacter Character { get; private set; }

    /// <summary>Raised with the character and the faction to lock it to, or null to clear its lock.</summary>
    public event Action<WGFactionLockCharacter, string?>? OnChange;

    private string? Chosen => Choice.ItemCount > 0 ? _factions[Choice.SelectedId] : null;

    public WGFactionLockRow(IPrototypeManager proto, WGFactionLockCharacter character)
    {
        _proto = proto;
        _factions = WGFactionLockPolicy.LockableFactions(proto).ToList();
        Character = character;
        AddStyleClass("BackgroundDark");
        HorizontalExpand = true;

        var name = new Label
        {
            Text = character.Name,
            ToolTip = character.Name,
            MouseFilter = MouseFilterMode.Stop,
            StyleClasses = { StyleBase.StyleClassLabelHeading },
            HorizontalExpand = true,
            ClipText = true,
        };
        var slot = new Label
        {
            Text = Loc.GetString("wg-faction-lock-panel-slot", ("slot", character.Slot)),
            StyleClasses = { StyleBase.StyleClassLabelSubText },
        };
        var top = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        top.AddChild(name);
        top.AddChild(_tag);
        top.AddChild(slot);

        for (var i = 0; i < _factions.Count; i++)
        {
            Choice.AddItem(WGFactionLockPolicy.DisplayName(_factions[i], proto), i);
        }

        Choice.OnItemSelected += args =>
        {
            Choice.SelectId(args.Id);
            Arm();
        };
        Set.OnPressed += _ => OnChange?.Invoke(Character, Chosen);
        Replace.OnPressed += _ => OnChange?.Invoke(Character, Chosen);
        Clear.OnPressed += _ => OnChange?.Invoke(Character, null);
        _tools.AddChild(Choice);
        _tools.AddChild(Set);
        _tools.AddChild(Replace);
        _tools.AddChild(Clear);

        var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 3, Margin = new Thickness(8, 5), HorizontalExpand = true };
        body.AddChild(top);
        body.AddChild(_about);
        body.AddChild(_lock);
        body.AddChild(_allies);
        body.AddChild(_tools);
        AddChild(body);
        Pick(character.Faction);
        Arm();
    }

    /// <summary>Shows a character's data, and where it is if it is the one being played.</summary>
    public void Update(WGFactionLockCharacter character, WGFactionLockPlace? place, bool canChange)
    {
        var changed = Character.Faction != character.Faction;
        Character = character;
        _tag.Text = place switch
        {
            WGFactionLockPlace.Round => Loc.GetString("wg-faction-lock-panel-tag-round"),
            WGFactionLockPlace.Lobby => Loc.GetString("wg-faction-lock-panel-tag-lobby"),
            _ => string.Empty,
        };
        _tag.Visible = place != null;

        var about = new List<string>();
        if (_proto.TryIndex<SpeciesPrototype>(character.Species, out var species))
            about.Add(Loc.GetString(species.Name));
        if (character.Job != null && _proto.TryIndex<JobPrototype>(character.Job, out var job))
        {
            about.Add(Loc.GetString(WGFactionLockPolicy.IsAllowed(character.Faction, job)
                ? "wg-faction-lock-panel-job"
                : "wg-faction-lock-panel-job-blocked", ("job", job.LocalizedName)));
        }
        _about.Visible = about.Count > 0;
        _about.SetMessage(FormattedMessage.FromUnformatted(string.Join(" · ", about)));

        var faction = character.Faction;
        _lock.Text = faction == null
            ? Loc.GetString("wg-faction-lock-panel-unlocked")
            : Loc.GetString("wg-faction-lock-panel-locked", ("faction", WGFactionLockPolicy.DisplayName(faction, _proto)));
        _lock.FontColorOverride = faction != null && _proto.TryIndex<CompanyPrototype>(faction, out var company) ? company.Color : null;

        var allies = faction == null
            ? new List<string>()
            : _factions.Where(other => other != faction && WGFactionLockPolicy.SameSide(other, faction))
                .Select(other => WGFactionLockPolicy.DisplayName(other, _proto))
                .ToList();
        _allies.Visible = allies.Count > 0;
        _allies.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-faction-lock-panel-allies", ("factions", string.Join(", ", allies)))));

        _tools.Visible = canChange;
        if (!changed)
            return;

        Pick(faction);
        Arm();
    }

    /// <summary>Picks a faction in the dropdown as the viewer would.</summary>
    public void Pick(string? faction)
    {
        if (faction != null && _factions.IndexOf(faction) is >= 0 and var index)
            Choice.SelectId(index);
    }

    /// <summary>Shows the buttons that fit the lock and the choice, and drops a first press that was meant for another.</summary>
    public void Arm()
    {
        var locked = Character.Faction != null;
        Set.Visible = !locked;
        Set.Disabled = Chosen == null;
        Replace.Visible = locked;
        Replace.WgCancel();
        Replace.Disabled = Chosen == null || Chosen == Character.Faction;
        Clear.Visible = locked;
        Clear.WgCancel();
    }
}
