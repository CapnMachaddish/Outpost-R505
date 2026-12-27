using Content.Server._WG.EmoteVoices;
using Content.Server.Chat.Systems;
using Content.Server.Speech.EntitySystems;
using Content.Shared._WG.Biotype;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Biotype;

/// <summary>
/// Gives a synthetic body the machine sounds its species has none of: a synthetic Vulpkanin may buzz, beep and chime, but
/// its emote sounds are still a Vulpkanin's.
/// </summary>
public sealed partial class WGSyntheticEmoteSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EmoteVoiceSystem _emoteVoice = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<EmoteSoundsPrototype> MachineSounds = "UnisexSilicon";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        // Last, so a mute, a mumble and the species' own sounds all come first.
        SubscribeLocalEvent<WGBiotypeComponent, EmoteEvent>(OnEmote, after: new[] { typeof(VocalSystem) });
    }

    private void OnEmote(Entity<WGBiotypeComponent> ent, ref EmoteEvent args)
    {
        if (args.Handled || ent.Comp.Biotype != WGBiotype.Synthetic || !args.Emote.Category.HasFlag(EmoteCategory.Vocal))
            return;

        if (_prototypes.TryIndex(MachineSounds, out var sounds) && sounds.Sounds.ContainsKey(args.Emote.ID))
            args.Handled = _chat.TryPlayEmoteSound(ent, sounds, args.Emote, _emoteVoice.AtPitch(ent, sounds, args.Emote.ID));
    }
}
