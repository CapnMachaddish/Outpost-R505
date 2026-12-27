using Content.Shared._WG.Performance; // WOLFGATE(Performance)
using Content.Shared.Sound.Components;
using Content.Server.Body.Components;


using Robust.Shared.Audio.Systems;
using Content.Server.Body.Systems;

namespace Content.Shared.Sound.Systems;

public sealed class InternalsNoiseSystem : EntitySystem
{

    [Dependency] private readonly InternalsSystem _internals = default!;

    // [Dependency] private readonly SharedAudioSystem _audio = default!; // WOLFGATE(Performance): replaced below
    [Dependency] private readonly SharedWGLightSoundSystem _wgLightSound = default!; // WOLFGATE(Performance)


    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EmitSoundOnInternalsActiveComponent, InhaleLocationEvent>(OnInhaleLocation);
    }

    public void OnInhaleLocation(Entity<EmitSoundOnInternalsActiveComponent> ent, ref InhaleLocationEvent args)
    {
        if (_internals.AreInternalsWorking(ent))
            // _audio.PlayPvs(ent.Comp.Sound, ent.Owner);
            _wgLightSound.PlayPvs(ent.Comp.Sound, ent.Owner); // WOLFGATE(Performance): breathing makes no sound entity

    }

}