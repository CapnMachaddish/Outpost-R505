using Content.Shared._WG.Biotype;
using Content.Shared._WG.Trinary;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Trinary;

/// <summary>
/// Builds the Trinary channel into the bodies that have it: every body of the Synthetic biotype, and the species whose own
/// body carries <see cref="WGTrinaryComponent"/>. It needs no headset and no key, and stays when the keys are cut out.
/// Cyborgs and AIs have it in their prototypes.
/// </summary>
public sealed partial class WGTrinarySystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    public static readonly ProtoId<RadioChannelPrototype> Channel = "Trinary";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTrinaryComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGBiotypeSettledEvent>(OnBiotypeSettled);
    }

    private void OnMapInit(Entity<WGTrinaryComponent> ent, ref MapInitEvent args)
    {
        Give(ent);
    }

    /// <summary>A body may have changed its biotype or its species, and its radio with either.</summary>
    private void OnBiotypeSettled(ref WGBiotypeSettledEvent args)
    {
        if (args.Biotype != WGBiotype.Synthetic && !HasItsOwn(args.Species))
        {
            Take(args.Mob);
            return;
        }

        EnsureComp<WGTrinaryComponent>(args.Mob);
        if (LifeStage(args.Mob) >= EntityLifeStage.MapInitialized)
            Give(args.Mob);
    }

    private bool HasItsOwn(SpeciesPrototype species)
    {
        return _prototypes.TryIndex(species.Prototype, out var body) && body.HasComp<WGTrinaryComponent>(EntityManager.ComponentFactory);
    }

    private void Give(EntityUid body)
    {
        EnsureComp<IntrinsicRadioReceiverComponent>(body);
        var active = EnsureComp<ActiveRadioComponent>(body);
        if (!TryComp<IntrinsicRadioTransmitterComponent>(body, out var transmitter))
        {
            // A new one starts on the common channel.
            transmitter = AddComp<IntrinsicRadioTransmitterComponent>(body);
            transmitter.Channels.Clear();
        }

        // Where the body holds keys of its own, they decide the channels each time one goes in or out. Asking for that now
        // would take channels away that came from elsewhere, such as the common one of a Synthetic body.
        if (TryComp<EncryptionKeyHolderComponent>(body, out var holder) && holder.WgBuiltInChannels.Add(Channel))
        {
            holder.Channels.Add(Channel);
            Dirty(body, holder);
        }

        transmitter.Channels.Add(Channel);
        active.Channels.Add(Channel);
    }

    private void Take(EntityUid body)
    {
        if (!RemComp<WGTrinaryComponent>(body))
            return;

        var hasKeys = TryComp<EncryptionKeyHolderComponent>(body, out var holder);
        if (hasKeys && holder!.WgBuiltInChannels.Remove(Channel))
        {
            holder.Channels.Remove(Channel);
            Dirty(body, holder);
        }

        if (TryComp<IntrinsicRadioTransmitterComponent>(body, out var transmitter))
        {
            transmitter.Channels.Remove(Channel);
            if (transmitter.Channels.Count == 0 && !hasKeys)
                RemComp(body, transmitter);
        }

        if (!TryComp<ActiveRadioComponent>(body, out var active))
            return;

        active.Channels.Remove(Channel);
        if (active.Channels.Count > 0 || hasKeys || active.ReceiveAllChannels)
            return;

        RemComp(body, active);
        RemComp<IntrinsicRadioReceiverComponent>(body);
    }
}
