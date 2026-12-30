using System.Linq;
using Content.Server.Chat.Systems;
using Content.Server.Speech;
using Content.Server.Speech.Components;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.HelmLink;
using Content.Shared.Holopad;
using Robust.Shared.Player;

namespace Content.Server._WG.HelmLink;

public sealed partial class WGHelmLinkSystem
{
    /// <summary>The holopads someone plugged in is on: those whose window they have open, and those that show them in a call.</summary>
    private HashSet<EntityUid> Holopads(EntityUid pilot)
    {
        var pads = _ui.GetActorUis(pilot).Where(window => window.Key is HolopadUiKey.InteractionWindow).Select(window => window.Entity).ToHashSet();
        if (TryComp<HolopadUserComponent>(pilot, out var user))
            pads.UnionWith(user.LinkedHolopads.Select(pad => pad.Owner));

        return pads;
    }

    /// <summary>A holopad in a call hears them, however far off their body sits. One that hears the body itself takes the words once.</summary>
    private void TellHolopads(EntityUid pilot, string message, LanguagePrototype? language)
    {
        foreach (var pad in Holopads(pilot))
        {
            if (!HasComp<ActiveListenerComponent>(pad))
                continue;

            var attempt = new ListenAttemptEvent(pilot);
            RaiseLocalEvent(pad, attempt);
            if (!attempt.Cancelled)
                RaiseLocalEvent(pad, new ListenEvent(message, pilot, language));
        }
    }

    /// <summary>They hear the other end of a call on a holopad they use, as if they stood beside it.</summary>
    private void OnHologramSpoke(ExpandICChatRecipientsEvent args)
    {
        var pilots = EntityQueryEnumerator<WGHelmLinkComponent, ActorComponent>();
        while (pilots.MoveNext(out var pilot, out _, out var actor))
        {
            if (!args.Recipients.ContainsKey(actor.PlayerSession)
                && Holopads(pilot).Any(pad => pad == args.Source || CompOrNull<HolopadComponent>(pad)?.Hologram?.Owner == args.Source))
                args.Recipients.Add(actor.PlayerSession, new ChatSystem.ICChatRecipientData(0f, false));
        }
    }
}
