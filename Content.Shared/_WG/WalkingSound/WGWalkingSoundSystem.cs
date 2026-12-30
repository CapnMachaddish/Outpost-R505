using System.Diagnostics.CodeAnalysis;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared.Movement.Components;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.WalkingSound;

/// <summary>Gives a character the walking sound picked in their profile and looks it up for their steps.</summary>
public sealed partial class WGWalkingSoundSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobMoverComponent, ProfileLoadFinishedEvent>(OnProfileLoadFinished);
    }

    private void OnProfileLoadFinished(Entity<MobMoverComponent> ent, ref ProfileLoadFinishedEvent args)
    {
        if (args.Profile != null)
            SetWalkingSound(ent, args.Profile.WalkingSound);
    }

    /// <summary>Sets the sound of the entity's steps without shoes.</summary>
    public void SetWalkingSound(EntityUid uid, ProtoId<WGWalkingSoundPrototype> sound)
    {
        if (sound == WGWalkingSoundRules.Default)
        {
            RemComp<WGWalkingSoundComponent>(uid);
            return;
        }

        var comp = EnsureComp<WGWalkingSoundComponent>(uid);
        comp.Sound = sound;
        Dirty(uid, comp);
    }

    /// <summary>The picked sound of the entity's steps without shoes, if it has one.</summary>
    public bool TryGetWalkingSound(EntityUid uid, [NotNullWhen(true)] out SoundSpecifier? sound)
    {
        sound = null;
        if (TryComp<WGWalkingSoundComponent>(uid, out var comp) && _proto.TryIndex(comp.Sound, out var picked))
            sound = picked.Sound;

        return sound != null;
    }
}
