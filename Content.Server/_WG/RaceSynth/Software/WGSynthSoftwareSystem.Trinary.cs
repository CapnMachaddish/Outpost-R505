using Content.Server._WG.PlayerAsk;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared.Chat;
using Content.Shared.Popups;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSynth.Software;

public sealed partial class WGSynthSoftwareSystem
{
    private static readonly ProtoId<RadioChannelPrototype> Trinary = "Trinary";
    private static readonly TimeSpan CopyCheck = TimeSpan.FromSeconds(1);

    private TimeSpan _nextCopyCheck;

    private void InitializeTrinary()
    {
        SubscribeLocalEvent<WGSynthMemoryComponent, WGAskAcceptedEvent>(OnAskAccepted);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCopyCheck)
            return;

        _nextCopyCheck = _timing.CurTime + CopyCheck;
        UpdateAppetites();
        UpdateWindows();

        var query = EntityQueryEnumerator<WGProgramCopyComponent, WGSynthMemoryComponent>();
        while (query.MoveNext(out var uid, out var copy, out var memory))
        {
            if (!Agreed((uid, memory), copy))
                StopCopy((uid, copy), "wg-software-copy-lost");
            else if (_timing.CurTime >= copy.End)
                FinishCopy((uid, memory), copy);
        }
    }

    /// <summary>Whether a body has the channel built in. A copy can't come through a headset.</summary>
    private bool HasTrinary(EntityUid uid)
    {
        return TryComp<ActiveRadioComponent>(uid, out var radio) && radio.Channels.Contains(Trinary);
    }

    /// <summary>Whether a body can be reached over Trinary now: awake, played, and with the channel in it.</summary>
    private bool OnTrinary(EntityUid uid)
    {
        return HasComp<ActorComponent>(uid) && !Paused(uid) && !_ready.IsOut(uid) && HasTrinary(uid);
    }

    /// <summary>The name the others hear on the channel, so a disguised voice stays one.</summary>
    private string VoiceOf(EntityUid uid)
    {
        var ev = new TransformSpeakerNameEvent(uid, Name(uid));
        RaiseLocalEvent(uid, ev);
        return ev.VoiceName;
    }

    private void OnOfferMessage(Entity<WGSynthMemoryComponent> ent, ref WGProgramOfferMessage args)
    {
        if (args.Actor == ent.Owner)
            SetOffer(ent, args.On ? args.Program : null);
    }

    /// <summary>Offers a program to everyone on Trinary who runs programs, or takes the offer back, which also stops a copy going out.</summary>
    public bool SetOffer(Entity<WGSynthMemoryComponent> body, string? id)
    {
        if (id == null)
        {
            body.Comp.Offer = null;
            StopSending(body);
            Push(body);
            return true;
        }

        if (!TryGetCore(body, out var core) || !core.Comp.Library.Contains(id) || body.Comp.Offer?.Id == id)
            return false;

        if (!OnTrinary(body))
        {
            _ready.Tell(body, "wg-software-no-trinary");
            return false;
        }

        if (_timing.CurTime < body.Comp.NextOffer)
        {
            _ready.Tell(body, "wg-software-offer-wait");
            return false;
        }

        StopSending(body);
        body.Comp.Offer = id;
        body.Comp.NextOffer = _timing.CurTime + core.Comp.OfferWait;
        _radio.SendRadioMessage(body, Loc.GetString("wg-software-offer-radio", ("program", NameOf(id))), Trinary, body);
        Push(body);
        return true;
    }

    private void OnTakeMessage(Entity<WGSynthMemoryComponent> ent, ref WGProgramTakeMessage args)
    {
        if (args.Actor == ent.Owner && TryGetEntity(args.From, out var from))
            TryRequest(ent, from.Value);
    }

    /// <summary>Asks someone for the program they offer. Its yes comes back as <see cref="WGAskAcceptedEvent"/>.</summary>
    public bool TryRequest(Entity<WGSynthMemoryComponent> taker, EntityUid from)
    {
        if (!TryGetCore(taker, out var core) || !CanCopy(taker, core, from, out var program))
            return false;

        if (!_ask.TryAsk(taker, from, core.Comp.Alert, core.Comp.AskTime))
        {
            _ready.Tell(taker, "wg-software-ask-busy");
            return false;
        }

        taker.Comp.Wanted = program;
        _ready.Tell(taker, "wg-software-ask-sent");
        _popup.PopupEntity(Loc.GetString("wg-software-ask", ("name", VoiceOf(taker)), ("program", NameOf(program))), from, from, PopupType.Medium);
        return true;
    }

    private bool CanCopy(Entity<WGSynthMemoryComponent> taker, Entity<WGSynthCoreComponent> core, EntityUid from, out ProtoId<WGSynthProgramPrototype> program)
    {
        program = default;
        if (from == taker.Owner || !TryComp(from, out WGSynthMemoryComponent? memory) || memory.Offer is not { } offer
            || !OnTrinary(from) || !OnTrinary(taker))
        {
            _ready.Tell(taker, "wg-software-offer-gone");
            return false;
        }

        if (HasComp<WGProgramCopyComponent>(taker) || IsSending(from))
        {
            _ready.Tell(taker, "wg-software-copy-busy");
            return false;
        }

        program = offer;
        return !core.Comp.Library.Contains(offer);
    }

    private void OnAskAccepted(Entity<WGSynthMemoryComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (!TryGetCore(ent, out var core) || args.Alert != core.Comp.Alert)
            return;

        if (ent.Comp.Wanted is not { } wanted || !CanCopy(ent, core, args.Asked, out var program) || program != wanted
            || !TryComp<ActorComponent>(ent, out var taker) || !TryComp<ActorComponent>(args.Asked, out var sender))
        {
            _ready.Tell(args.Asked, "wg-software-copy-lost");
            return;
        }

        ent.Comp.Wanted = null;
        var copy = EnsureComp<WGProgramCopyComponent>(ent);
        copy.From = args.Asked;
        copy.Program = wanted;
        copy.End = _timing.CurTime + core.Comp.CopyTime;
        copy.Sender = sender.PlayerSession.UserId;
        copy.Taker = taker.PlayerSession.UserId;
        _ready.Tell(ent, "wg-software-copy-start");
        _ready.Tell(args.Asked, "wg-software-copy-start");
        Push(ent);
    }

    /// <summary>Whether both can still be reached, are played by the two who agreed, and the offer stands.</summary>
    private bool Agreed(Entity<WGSynthMemoryComponent> taker, WGProgramCopyComponent copy)
    {
        return !TerminatingOrDeleted(copy.From) && OnTrinary(taker) && OnTrinary(copy.From)
               && CompOrNull<WGSynthMemoryComponent>(copy.From)?.Offer == copy.Program
               && Comp<ActorComponent>(taker).PlayerSession.UserId == copy.Taker
               && Comp<ActorComponent>(copy.From).PlayerSession.UserId == copy.Sender;
    }

    private void FinishCopy(Entity<WGSynthMemoryComponent> taker, WGProgramCopyComponent copy)
    {
        var program = copy.Program;
        var from = copy.From;
        RemComp<WGProgramCopyComponent>(taker);
        if (Learn(taker, program))
            _popup.PopupEntity(Loc.GetString("wg-software-copy-done", ("program", NameOf(program))), taker, taker, PopupType.Medium);

        _ready.Tell(from, "wg-software-copy-sent");
    }

    private void StopCopy(Entity<WGProgramCopyComponent> taker, LocId reason)
    {
        var from = taker.Comp.From;
        RemComp(taker, taker.Comp);
        _ready.Tell(taker, reason);
        if (!TerminatingOrDeleted(from))
            _ready.Tell(from, reason);

        Push(taker);
    }

    private void OnStopMessage(Entity<WGSynthMemoryComponent> ent, ref WGProgramStopMessage args)
    {
        if (args.Actor == ent.Owner && TryComp(ent, out WGProgramCopyComponent? copy))
            StopCopy((ent, copy), "wg-software-copy-stopped");
    }

    private bool IsSending(EntityUid from)
    {
        var query = AllEntityQuery<WGProgramCopyComponent>();
        while (query.MoveNext(out var copy))
        {
            if (copy.From == from)
                return true;
        }

        return false;
    }

    private void StopSending(EntityUid from)
    {
        var query = AllEntityQuery<WGProgramCopyComponent>();
        while (query.MoveNext(out var uid, out var copy))
        {
            if (copy.From == from)
                StopCopy((uid, copy), "wg-software-copy-stopped");
        }
    }

    /// <summary>Ends whatever this body offers, asks for, sends or takes.</summary>
    private void StopTrade(Entity<WGSynthMemoryComponent> body)
    {
        body.Comp.Offer = null;
        body.Comp.Wanted = null;
        StopSending(body);
        if (TryComp(body, out WGProgramCopyComponent? copy))
            StopCopy((body, copy), "wg-software-copy-stopped");
    }

    private void FillTrade(Entity<WGSynthMemoryComponent> body, Entity<WGSynthCoreComponent> core, WGSoftwareEntry entry)
    {
        if (TryComp(body, out WGProgramCopyComponent? copy) && !TerminatingOrDeleted(copy.From))
        {
            entry.Copying = NameOf(copy.Program);
            entry.CopyFrom = VoiceOf(copy.From);
            entry.CopyLeft = (float) Math.Max(0, (copy.End - _timing.CurTime).TotalSeconds);
        }

        if (!OnTrinary(body))
            return;

        var query = EntityQueryEnumerator<WGSynthMemoryComponent>();
        while (query.MoveNext(out var uid, out var memory))
        {
            if (uid == body.Owner || memory.Offer is not { } offer || core.Comp.Library.Contains(offer) || !OnTrinary(uid))
                continue;

            entry.Offers.Add(new WGProgramOfferEntry { From = GetNetEntity(uid), Name = VoiceOf(uid), Program = NameOf(offer) });
        }
    }
}
