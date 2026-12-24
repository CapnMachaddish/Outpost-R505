using System.Linq;
using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.RaceGoblin.Kitbash;

/// <summary>The oddities of kitbashed tools: a rattle, a squeak, a smell. All for show.</summary>
public sealed partial class WGToolQuirkSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGToolQuirkComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Gives a tool a quirk at random.</summary>
    public void Give(EntityUid uid)
    {
        var quirks = _prototypes.EnumeratePrototypes<WGToolQuirkPrototype>().OrderBy(quirk => quirk.ID).ToList();
        if (quirks.Count > 0)
            EnsureComp<WGToolQuirkComponent>(uid).Quirk = _random.Pick(quirks).ID;
    }

    private void OnExamined(Entity<WGToolQuirkComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && _prototypes.TryIndex(ent.Comp.Quirk, out var quirk))
            args.PushMarkup(Loc.GetString(quirk.Examine));
    }

    /// <summary>Has a tool act up in use. It is shown and heard at the user, since a rigged tool may be about to fall to bits.</summary>
    public void ActUp(EntityUid uid, EntityUid user)
    {
        if (!TryComp<WGToolQuirkComponent>(uid, out var comp) || !_prototypes.TryIndex(comp.Quirk, out var quirk) || !_random.Prob(quirk.Chance))
            return;

        _audio.PlayPvs(quirk.Sound, user);
        if (quirk.Effect is { } effect)
            SpawnAtPosition(effect, _transform.GetMoverCoordinates(user));
        if (quirk.Popup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup, ("tool", uid)), user, user);
    }
}
