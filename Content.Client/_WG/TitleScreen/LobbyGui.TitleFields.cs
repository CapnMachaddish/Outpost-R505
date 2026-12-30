using Content.Client._WG.CharacterPreview;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.TitleScreen;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.TitleScreen;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client.Lobby.UI;

public sealed partial class LobbyGui
{
    [Dependency] private IResourceCache _fieldResources = default!;
    [Dependency] private IConfigurationManager _fieldCfg = default!;
    [Dependency] private IEntitySystemManager _fieldSystems = default!;

    private readonly WGRichFieldText _richFields = new();
    private WGTitleScreenSystem? _fieldSystem;

    /// <summary>The sheet the fields' fonts were last made for; a change of skin brings another.</summary>
    private Stylesheet? _fieldsBuiltOn;

    private bool _countdownShown = true;

    /// <summary>Follows the panel's values for the title screen's text fields while the lobby is open.</summary>
    protected override void EnteredTree()
    {
        base.EnteredTree();
        _fieldSystem = _fieldSystems.GetEntitySystem<WGTitleScreenSystem>();
        _fieldSystem.FieldsChanged += ApplyFields;
        ApplyFields();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_fieldSystem != null)
            _fieldSystem.FieldsChanged -= ApplyFields;
        _fieldSystem = null;
    }

    /// <summary>Gives each field the panel's size, colour, shadow and visibility, or its own where the panel set none.</summary>
    /// <remarks>Only these six fields are looked up, so no value can reach a button.</remarks>
    public void ApplyFields()
    {
        var settings = _fieldSystem?.FieldSettings ?? new WGTitleFieldSettings();
        var skin = WolfgateSkins.Get(_fieldCfg.GetCVar(WolfgateCVars.UiStyle));
        Font Display(int size) => _fieldResources.GetFont(skin.DisplayFonts, size);
        Font Body(int size, bool bold = false) => _fieldResources.NotoStack(variation: bold ? "Bold" : "Regular", size: size);

        // The countdown and its copy in the menu are one field; only the one over the character has a shadow.
        var countdown = settings.Get(WGTitleFields.Countdown);
        var countdownFont = countdown.Size is { } countdownSize ? Display(countdownSize) : null;
        SetLabel(StartTime, countdownFont, countdown);
        SetLabel(MenuStartTime, countdownFont, countdown);
        _countdownShown = countdown.Shown;
        if (StartTime.Parent is WGSoftShadow countdownShadow)
        {
            countdownShadow.Strength = countdown.Shadow ?? WGTitleFields.CountdownShadow;
            countdownShadow.Visible = countdown.Shown;
        }

        SyncCountdown();

        var title = settings.Get(WGTitleFields.Title);
        _richFields.Set(ServerName, title.Size is { } titleSize ? Display(titleSize) : null, ColorOf(title));
        TitleWordmark.FallbackShown = title.Shown;

        // The name is the main line; the lines under it keep their share of its size.
        var plate = settings.Get(WGTitleFields.NamePlate);
        var plateFont = plate.Size is { } plateSize
            ? Body(WGTitleFields.Scaled(plateSize, WGTitleFields.BodySize, WGTitleFields.NamePlateSize))
            : null;
        _richFields.Set(CharacterPreview.NameLine, plate.Size is { } nameSize ? Body(nameSize, true) : null, ColorOf(plate));
        _richFields.Set(CharacterPreview.CompanyLine, plateFont, ColorOf(plate));
        SetLabel(CharacterPreview.BalanceLine, plateFont, plate);
        SetLabel(CharacterPreview.CoinsLine, plateFont, plate);
        if (CharacterPreview.NamePlate is { } plateShadow)
        {
            plateShadow.Strength = plate.Shadow ?? WGTitleFields.NamePlateShadow;
            plateShadow.Visible = plate.Shown;
        }

        var time = settings.Get(WGTitleFields.StationTime);
        SetLabel(StationTime, time.Size is { } timeSize ? Body(timeSize) : null, time);
        StationTime.Visible = time.Shown;

        var song = settings.Get(WGTitleFields.Song);
        _richFields.Set(LobbySong, song.Size is { } songSize ? Body(songSize) : null, ColorOf(song));
        LobbySong.Visible = song.Shown;

        // The card's heading keeps its share of the text's size, and the colour of the notice's kind.
        var notice = settings.Get(WGTitleFields.Notice);
        _richFields.Set(SymphonyNotice.Body, notice.Size is { } noticeSize ? Body(noticeSize) : null, ColorOf(notice));
        SymphonyNotice.Heading.FontOverride = notice.Size is { } headingSize
            ? Display(WGTitleFields.Scaled(headingSize, WGTitleFields.NoticeHeadingSize, WGTitleFields.BodySize))
            : null;
        SymphonyNotice.Shown = notice.Shown;

        _fieldsBuiltOn = UserInterfaceManager.Stylesheet;
        _richFields.Commit(_fieldsBuiltOn);
    }

    /// <summary>Remakes the fields' fonts after a change of skin, and recolours rich text the game has just replaced.</summary>
    public void SyncFields()
    {
        if (!ReferenceEquals(UserInterfaceManager.Stylesheet, _fieldsBuiltOn))
            ApplyFields();
        else
            _richFields.Sync();
    }

    private static void SetLabel(Label label, Font? font, WGTitleFieldStyle style)
    {
        label.FontOverride = font;
        label.FontColorOverride = ColorOf(style);
    }

    private static Color? ColorOf(WGTitleFieldStyle style)
    {
        return style.Color != null && Color.TryFromHex(style.Color, out var color) ? color : null;
    }
}
