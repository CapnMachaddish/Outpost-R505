using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.RaceProtogen;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceIpc;

/// <summary>The wheel of screen faces: a ring of groups, and a ring of moods or pictures behind each.</summary>
public sealed class WGLiveScreenWheel : RadialMenu
{
    private const string MoodRing = "Moods";

    private readonly IPrototypeManager _prototypes;
    private readonly SpriteSystem _sprites;

    /// <summary>Raised with the face the player picked, or null for the character's own.</summary>
    public event Action<ProtoId<MarkingPrototype>?>? OnPicked;

    /// <summary>Raised with the mood the player picked.</summary>
    public event Action<ProtoId<WGVisorMoodPrototype>>? OnMoodPicked;

    /// <param name="moods">The moods of a screen the player made, or none for a character without one.</param>
    /// <param name="own">The screen marking the character wears, if it has one.</param>
    public WGLiveScreenWheel(
        List<WGVisorMoodPrototype> moods,
        List<WGIpcScreenGroupPrototype> groups,
        IPrototypeManager prototypes,
        SpriteSystem sprites,
        string? own)
    {
        _prototypes = prototypes;
        _sprites = sprites;

        BackButtonStyleClass = "RadialMenuBackButton";
        CloseButtonStyleClass = "RadialMenuCloseButton";
        HorizontalExpand = true;
        VerticalExpand = true;
        // Only how close to the screen's edge the wheel's center can open.
        MinSize = new Vector2(450, 450);

        var main = MakeRing("Main");
        var rings = new List<RadialContainer>();
        if (moods.Count > 0)
        {
            var open = MakeButton(Loc.GetString("wg-ipc-screen-group-moods"), null);
            open.TargetLayer = MoodRing;
            AddIcon(open, WGFontAwesome.Label("masks-theater", 24));
            main.AddChild(open);

            var ring = MakeRing(MoodRing);
            foreach (var mood in moods)
            {
                ring.AddChild(MakeMood(mood));
            }

            rings.Add(ring);
        }

        foreach (var group in groups)
        {
            if (group.Screens.Count == 0)
                continue;

            var open = MakeButton(Loc.GetString(group.Name), group.Screens[0].Id);
            open.TargetLayer = group.ID;
            main.AddChild(open);

            var ring = MakeRing(group.ID);
            foreach (var screen in group.Screens)
            {
                ring.AddChild(MakeFace(screen, Loc.GetString($"marking-{screen.Id}"), screen.Id));
            }

            rings.Add(ring);
        }

        var back = MakeFace(null, Loc.GetString("wg-ipc-screen-own"), moods.Count > 0 ? null : own);
        if (moods.Count > 0)
            AddIcon(back, WGFontAwesome.Label("rotate-left", 24));
        main.AddChild(back);

        // The first ring added is the one shown first.
        AddChild(main);
        foreach (var ring in rings)
        {
            AddChild(ring);
        }
    }

    private static RadialContainer MakeRing(string name)
    {
        return new RadialContainer
        {
            Name = name,
            HorizontalExpand = true,
            VerticalExpand = true,
            InitialRadius = 100,
            ReserveSpaceForHiddenChildren = false,
        };
    }

    private RadialMenuTextureButtonWithSector MakeFace(ProtoId<MarkingPrototype>? face, string name, string? art)
    {
        var button = MakeButton(name, art);
        button.OnButtonUp += _ =>
        {
            OnPicked?.Invoke(face);
            Close();
        };
        return button;
    }

    private RadialMenuTextureButtonWithSector MakeMood(WGVisorMoodPrototype mood)
    {
        var button = MakeButton(Loc.GetString(mood.Name ?? string.Empty), null);
        AddIcon(button, WGVisorMoodWheel.IconOf(mood));
        button.OnButtonUp += _ =>
        {
            OnMoodPicked?.Invoke(mood.ID);
            Close();
        };
        return button;
    }

    private static void AddIcon(Control button, Control icon)
    {
        icon.HorizontalAlignment = HAlignment.Center;
        icon.VerticalAlignment = VAlignment.Center;
        icon.MouseFilter = MouseFilterMode.Ignore;
        button.AddChild(icon);
    }

    private RadialMenuTextureButtonWithSector MakeButton(string name, string? art)
    {
        var button = new RadialMenuTextureButtonWithSector
        {
            SetSize = new Vector2(64, 64),
            ToolTip = name,
        };

        if (art != null && _prototypes.TryIndex<MarkingPrototype>(art, out var marking) && marking.Sprites.Count > 0)
        {
            button.AddChild(new ScreenArt(_sprites.Frame0(marking.Sprites[0]))
            {
                SetSize = new Vector2(45, 45),
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        return button;
    }

    /// <summary>The few pixels of a screen marking that are the face, large enough to tell apart.</summary>
    private sealed class ScreenArt : Control
    {
        /// <summary>Where every face in ipc_screens.rsi is drawn, with a little of the head round it.</summary>
        private static readonly UIBox2 Region = new(11, 3, 20, 12);

        private readonly Texture _art;

        public ScreenArt(Texture art)
        {
            _art = art;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            handle.DrawTextureRectRegion(_art, PixelSizeBox, Region);
        }
    }
}
