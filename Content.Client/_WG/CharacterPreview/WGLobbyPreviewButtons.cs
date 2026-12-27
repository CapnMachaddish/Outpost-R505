using System.Numerics;
using Content.Client.Lobby;
using Content.Client.Resources;
using Content.Shared._WG.CharacterPreview;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Client._WG.CharacterPreview;

/// <summary>Square toggles under the lobby's character preview: wear clothes, and turn on its own.</summary>
public sealed partial class WGLobbyPreviewButtons : BoxContainer
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private const float ButtonSize = 28f;
    private const float IconSize = 18f;

    private static readonly ResPath ClothesIcon = new("/Textures/Interface/VerbIcons/outfit.svg.192dpi.png");
    private static readonly ResPath SpinIcon = new("/Textures/Interface/VerbIcons/rotate_cw.svg.192dpi.png");

    private readonly Button _clothes;
    private readonly Button _spin;

    public WGLobbyPreviewButtons()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 6;

        _clothes = Toggle(ClothesIcon, "wg-lobby-preview-clothes");
        _clothes.OnToggled += args =>
        {
            Save(CharacterPreviewCVars.LobbyClothes, args.Pressed);
            UserInterfaceManager.GetUIController<LobbyUIController>().WGRefreshLobbyPreview();
        };

        _spin = Toggle(SpinIcon, "wg-lobby-preview-spin");
        _spin.OnToggled += args => Save(CharacterPreviewCVars.LobbyAutoSpin, args.Pressed);

        AddChild(_clothes);
        AddChild(_spin);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _clothes.Pressed = _cfg.GetCVar(CharacterPreviewCVars.LobbyClothes);
        _spin.Pressed = _cfg.GetCVar(CharacterPreviewCVars.LobbyAutoSpin);
    }

    private void Save(CVarDef<bool> cvar, bool value)
    {
        _cfg.SetCVar(cvar, value);
        _cfg.SaveToFile();
    }

    private static Button Toggle(ResPath icon, string tooltip)
    {
        return new Button
        {
            ToggleMode = true,
            SetSize = new Vector2(ButtonSize, ButtonSize),
            ToolTip = Loc.GetString(tooltip),
            Children =
            {
                new TextureRect
                {
                    Texture = IoCManager.Resolve<IResourceCache>().GetTexture(icon),
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                    SetSize = new Vector2(IconSize, IconSize),
                    HorizontalAlignment = HAlignment.Center,
                    VerticalAlignment = VAlignment.Center,
                },
            },
        };
    }
}
