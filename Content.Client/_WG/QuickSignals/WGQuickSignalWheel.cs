using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.QuickSignals;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.QuickSignals;

/// <summary>The signal wheel: one sector per signal, each with its glyph over its short word, in the signal's colour.</summary>
public sealed class WGQuickSignalWheel : RadialMenu
{
    /// <summary>Raised with the signal the player picked.</summary>
    public event Action<ProtoId<WGQuickSignalPrototype>>? OnPicked;

    /// <summary>Raised when the player switches between everyone nearby, false, and their crew alone, true.</summary>
    public event Action<bool>? OnCrewOnly;

    private readonly Button _crew;

    public WGQuickSignalWheel(IPrototypeManager prototypes, bool inCrew, bool crewOnly)
    {
        BackButtonStyleClass = "RadialMenuBackButton";
        CloseButtonStyleClass = "RadialMenuCloseButton";
        HorizontalExpand = true;
        VerticalExpand = true;
        // Only how close to the screen's edge the wheel's center can open.
        MinSize = new Vector2(450, 450);

        var main = new RadialContainer
        {
            Name = "Main",
            HorizontalExpand = true,
            VerticalExpand = true,
            // With eleven sectors the ring's middle sits 130 px out, 74 px from one sector's middle to the next, and
            // the words' row 65 px across at its narrowest: room for a 32 px glyph over a six-letter word.
            InitialRadius = 75,
            ReserveSpaceForHiddenChildren = false,
        };

        foreach (var signal in prototypes.EnumeratePrototypes<WGQuickSignalPrototype>().OrderBy(s => s.Order).ThenBy(s => s.ID))
        {
            var id = signal.ID;
            var name = Loc.GetString(signal.Name);
            var button = new RadialMenuTextureButtonWithSector
            {
                SetSize = new Vector2(64, 64),
                ToolTip = signal.Locate ? Loc.GetString("wg-quick-signal-wheel-locates", ("signal", name)) : name,
            };
            var face = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            };
            if (WGQuickSignalIcons.Glyph(signal, 32) is { } glyph)
                face.AddChild(glyph);
            face.AddChild(new Label
            {
                Text = Loc.GetString(signal.Label),
                FontColorOverride = signal.Color,
                HorizontalAlignment = HAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
            button.AddChild(face);
            button.OnButtonUp += _ =>
            {
                OnPicked?.Invoke(id);
                Close();
            };
            main.AddChild(button);
        }

        AddChild(main);

        // Under the ring, over the area that closes the wheel, so switching leaves the wheel open.
        _crew = new Button
        {
            ToggleMode = true,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Bottom,
            ToolTip = Loc.GetString("wg-quick-signal-wheel-crew-tooltip"),
        };
        _crew.OnToggled += args =>
        {
            SetCrew(true, args.Pressed);
            OnCrewOnly?.Invoke(args.Pressed);
        };
        AddChild(_crew);
        SetCrew(inCrew, crewOnly);
    }

    /// <summary>Shows the switch to a player with a crew, set as they have it.</summary>
    public void SetCrew(bool inCrew, bool crewOnly)
    {
        // The menu hides every child that isn't its ring, so this is set after adding it.
        _crew.Visible = inCrew;
        _crew.Pressed = crewOnly;
        _crew.Text = Loc.GetString(crewOnly ? "wg-quick-signal-wheel-crew" : "wg-quick-signal-wheel-everyone");
    }
}
