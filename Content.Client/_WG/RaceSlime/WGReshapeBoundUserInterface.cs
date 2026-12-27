using System.Linq;
using Content.Shared._WG.RaceSlime;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;

namespace Content.Client._WG.RaceSlime;

/// <summary>The window a slime opens on itself to change its hair or height.</summary>
public sealed partial class WGReshapeBoundUserInterface : BoundUserInterface
{
    [Dependency] private MarkingManager _markings = default!;

    [ViewVariables]
    private WGReshapeWindow? _window;

    public WGReshapeBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGReshapeWindow>();
        _window.OnHair += hair => SendMessage(new WGReshapeHairMessage(hair));
        _window.OnHeight += shift => SendMessage(new WGReshapeHeightMessage(shift));

        if (!EntMan.TryGetComponent<HumanoidAppearanceComponent>(Owner, out var humanoid))
            return;

        var sprites = EntMan.System<SpriteSystem>();
        _window.SetStyles(_markings.MarkingsByCategoryAndSpeciesAndSex(MarkingCategories.Hair, humanoid.Species, humanoid.Sex)
            .Values
            .Where(style => style.Sprites.Count > 0)
            .Select(style => (style.ID, Loc.GetString($"marking-{style.ID}"), sprites.Frame0(style.Sprites[0])))
            .OrderBy(style => style.Item2, StringComparer.CurrentCulture)
            .ToList());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGReshapeState reshape)
            _window?.UpdateState(reshape);
    }
}
