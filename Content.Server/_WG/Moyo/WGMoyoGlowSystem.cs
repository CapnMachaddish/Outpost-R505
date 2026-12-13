using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared.Humanoid;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// A Moyo's light is its own colour. The antenna torch takes the colour of the antenna tips when the character loads,
/// and speech in light shows as a short pulse in the torch's colour, which bystanders see whether or not they can read
/// it. The torch's light is the one colour both use, so an emagged torch pulses in its new colour too.
/// </summary>
public sealed partial class WGMoyoGlowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPointLightSystem _light = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoGlowComponent, ProfileLoadFinishedEvent>(OnProfileLoaded);
        SubscribeLocalEvent<WGMoyoGlowComponent, EntitySpokeEvent>(OnSpoke);
    }

    /// <summary>Raised once the profile's markings are on the body. A body with no such marking keeps its torch as it is.</summary>
    private void OnProfileLoaded(Entity<WGMoyoGlowComponent> ent, ref ProfileLoadFinishedEvent args)
    {
        if (!TryComp(ent, out HumanoidAppearanceComponent? humanoid))
            return;

        foreach (var id in ent.Comp.Markings)
        {
            if (!humanoid.MarkingSet.TryGetMarking(ent.Comp.Category, id, out var marking))
                continue;

            if (marking.MarkingColors.Count > ent.Comp.Layer)
                _light.SetColor(ent, AtLeast(marking.MarkingColors[ent.Comp.Layer], ent.Comp.MinimumBrightness));
            return;
        }
    }

    private void OnSpoke(Entity<WGMoyoGlowComponent> ent, ref EntitySpokeEvent args)
    {
        // A light on a body shut in a locker would shine through it.
        if (args.Language.ID != ent.Comp.Language.Id ||
            _timing.CurTime < ent.Comp.NextFlash ||
            _container.IsEntityInContainer(ent) ||
            !_light.TryGetLight(ent, out var torch))
            return;

        ent.Comp.NextFlash = _timing.CurTime + ent.Comp.FlashCooldown;
        var flash = SpawnAttachedTo(ent.Comp.Flash, new EntityCoordinates(ent, Vector2.Zero));
        _light.SetColor(flash, torch.Color);
        if (args.IsWhisper)
            _light.SetRadius(flash, ent.Comp.WhisperRadius);
    }

    /// <summary>The colour, opaque, with its brightness raised to at least this and its hue kept.</summary>
    private static Color AtLeast(Color colour, float brightness)
    {
        var hsv = Color.ToHsv(colour);
        if (hsv.Z >= brightness)
            return colour.WithAlpha(1f);

        hsv.Z = brightness;
        return Color.FromHsv(hsv).WithAlpha(1f);
    }
}
