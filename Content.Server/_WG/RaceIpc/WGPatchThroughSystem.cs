using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._Mono.Radio;
using Content.Server._NF.Radio;
using Content.Server._WG.PlayerAsk;
using Content.Server.Chat.Systems;
using Content.Server.Radio;
using Content.Server.Radio.EntitySystems;
using Content.Shared._EinsteinEngines.Language.Systems;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Speech;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceIpc;

/// <summary>
/// Puts someone who agreed through on one of the machine's own channels. Their spoken words go out by the radio in the
/// machine's body or its headset, so its keys, jammers, telecom servers and range count as they do for its own voice, and the name on each line
/// says who it came through. Replies are whispered by the machine's speaker, which no microphone hears.
/// </summary>
public sealed partial class WGPatchThroughSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private HeadsetPunishmentSystem _punishment = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGIpcReadySystem _ready = default!;
    [Dependency] private WGMachinePowerSystem _power = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/tower-broadcast.svg.192dpi.png"));

    private readonly List<(Entity<WGPatchThroughComponent> Host, WGPatchEnd End)> _closing = new();
    private TimeSpan _next;

    /// <summary>Whether a line is sending or playing something now. Nothing said meanwhile is relayed, by any line.</summary>
    private bool _relaying;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPatchThroughComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGPatchThroughComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGPatchRadioComponent, RadioTransformMessageEvent>(OnTransform);
        SubscribeLocalEvent<WGPatchRadioComponent, RadioReceiveEvent>(OnReceive);
        SubscribeLocalEvent<WGPatchThroughComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPatchThroughComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPatchedThroughComponent, EntitySpokeEvent>(OnGuestSpoke);
        SubscribeLocalEvent<WGPatchedThroughComponent, ExaminedEvent>(OnGuestExamined);
        SubscribeLocalEvent<WGPatchedThroughComponent, ComponentShutdown>(OnGuestShutdown);
    }

    #region Offering

    private void OnGetVerbs(Entity<WGPatchThroughComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User
            || !HasComp<MobStateComponent>(args.Target) || !HasComp<SpeechComponent>(args.Target))
            return;

        var guest = args.Target;
        var category = new VerbCategory("wg-ipc-patch-verb-category", null);
        foreach (var id in Channels(ent).Select(found => found.Channel).Distinct())
        {
            if (!_prototypes.TryIndex(id, out var channel))
                continue;

            args.Verbs.Add(new InnateVerb
            {
                Text = channel.LocalizedName,
                Message = Loc.GetString("wg-ipc-patch-verb-desc"),
                Icon = Icon,
                Category = category,
                Act = () => TryOffer(ent, guest, id),
            });
        }
    }

    /// <summary>Offers someone a line on one of the machine's channels.</summary>
    public bool TryOffer(Entity<WGPatchThroughComponent> ent, EntityUid guest, ProtoId<RadioChannelPrototype> channel)
    {
        if (_ready.Refuses(ent))
            return false;

        if (!CanOpen(ent, guest, channel, out var reason))
        {
            _popup.PopupEntity(reason, ent, ent);
            return false;
        }

        var guestName = Identity.Entity(guest, EntityManager);
        if (!_ask.TryAsk(ent, guest, ent.Comp.Alert, ent.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-ipc-patch-asked", ("guest", guestName)), ent, ent);
            return false;
        }

        if (ent.Comp.Offer is { } old && old.Guest != guest && !TerminatingOrDeleted(old.Guest))
            _ask.TryWithdraw(ent, old.Guest, ent.Comp.Alert);

        ent.Comp.Offer = (guest, channel);
        var channelName = _prototypes.Index(channel).LocalizedName;
        _popup.PopupEntity(Loc.GetString("wg-ipc-patch-offer-self", ("guest", guestName), ("channel", channelName)), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-ipc-patch-offer-guest", ("host", Identity.Entity(ent, EntityManager)), ("channel", channelName)),
            ent, guest, PopupType.Medium);
        return true;
    }

    private bool CanOpen(
        Entity<WGPatchThroughComponent> ent,
        EntityUid guest,
        ProtoId<RadioChannelPrototype> channel,
        [NotNullWhen(false)] out string? reason)
    {
        reason = null;
        var guestName = ("guest", (object) Identity.Entity(guest, EntityManager));
        if (ent.Comp.Line != null)
            reason = Loc.GetString("wg-ipc-patch-busy");
        else if (_timing.CurTime < ent.Comp.NextLine)
            reason = Loc.GetString("wg-ipc-patch-soon", ("seconds", (int) Math.Ceiling((ent.Comp.NextLine - _timing.CurTime).TotalSeconds)));
        else if (FindRadio(ent, channel) == null)
            reason = Loc.GetString("wg-ipc-patch-no-channel");
        else if (!_blocker.CanSpeak(ent))
            reason = Loc.GetString("wg-ipc-refuse-mute");
        else if (!_power.Has(ent, ent.Comp.Draw * (float) ent.Comp.Length.TotalSeconds))
            reason = Loc.GetString(_power.RunsOnFood(ent) ? "wg-ipc-patch-hungry" : "wg-ipc-patch-no-charge");
        else if (HasComp<WGPatchedThroughComponent>(guest))
            reason = Loc.GetString("wg-ipc-patch-taken", guestName);
        else if (TryComp<WGPatchWaitComponent>(guest, out var wait) && _timing.CurTime < wait.Until)
            reason = Loc.GetString("wg-ipc-patch-guest-soon", guestName, ("seconds", (int) Math.Ceiling((wait.Until - _timing.CurTime).TotalSeconds)));
        else if (!InReach(ent, guest))
            reason = Loc.GetString("wg-ipc-patch-far", guestName);

        return reason == null;
    }

    private void OnAccepted(Entity<WGPatchThroughComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Alert || ent.Comp.Offer is not { } offer || offer.Guest != args.Asked)
            return;

        ent.Comp.Offer = null;
        string? reason = null;
        if (_ready.IsReady(ent) && CanOpen(ent, args.Asked, offer.Channel, out reason))
        {
            Open(ent, args.Asked, offer.Channel);
            return;
        }

        if (reason != null)
            _popup.PopupEntity(reason, ent, ent);

        _popup.PopupEntity(Loc.GetString("wg-ipc-patch-failed", ("host", Identity.Entity(ent, EntityManager))), ent, args.Asked);
    }

    #endregion

    #region The line

    private void Open(Entity<WGPatchThroughComponent> ent, EntityUid guest, ProtoId<RadioChannelPrototype> channel)
    {
        if (FindRadio(ent, channel) is not { } radio)
            return;

        ent.Comp.Line = new WGPatchLine
        {
            Guest = guest,
            Radio = radio,
            Channel = channel,
            Until = _timing.CurTime + ent.Comp.Length,
            HostAt = Transform(ent).Coordinates,
            GuestAt = Transform(guest).Coordinates,
            Sign = SpawnAttachedTo(ent.Comp.SignPrototype, new EntityCoordinates(ent, Vector2.Zero)),
        };
        EnsureComp<WGPatchRadioComponent>(radio).Host = ent;
        EnsureComp<WGPatchedThroughComponent>(guest).Host = ent;

        _audio.PlayPvs(ent.Comp.Sound, ent);
        var seconds = (int) ent.Comp.Length.TotalSeconds;
        _popup.PopupEntity(Loc.GetString("wg-ipc-patch-open-guest", ("seconds", seconds)), guest, guest, PopupType.Medium);
        Announce(ent, ent.Comp.Line, "wg-ipc-patch-notice-open");
    }

    /// <summary>Everyone on the channel is told that someone else is on it, and that what they say is played aloud.</summary>
    private void Announce(EntityUid host, WGPatchLine line, LocId text)
    {
        _radio.SendRadioMessage(host, Loc.GetString(text), line.Channel, line.Radio, language: SharedLanguageSystem.Universal);
    }

    /// <summary>Closes the line, tells both why and starts the wait for the next one, for the guest too.</summary>
    public void Close(Entity<WGPatchThroughComponent> ent, WGPatchEnd end)
    {
        if (ent.Comp.Line is not { } line)
            return;

        ent.Comp.Line = null;
        ent.Comp.NextLine = _timing.CurTime + ent.Comp.Cooldown;
        QueueDel(line.Sign);
        if (TryComp<WGPatchRadioComponent>(line.Radio, out var radio) && radio.LifeStage <= ComponentLifeStage.Running)
            RemComp(line.Radio, radio);

        if (TryComp<WGPatchedThroughComponent>(line.Guest, out var guest) && guest.LifeStage <= ComponentLifeStage.Running)
            RemComp(line.Guest, guest);

        var reason = Loc.GetString($"wg-ipc-patch-end-{end.ToString().ToLowerInvariant()}");
        if (!TerminatingOrDeleted(line.Guest))
        {
            EnsureComp<WGPatchWaitComponent>(line.Guest).Until = ent.Comp.NextLine;
            _popup.PopupEntity(reason, line.Guest, line.Guest, PopupType.Medium);
        }

        if (TerminatingOrDeleted(ent))
            return;

        _popup.PopupEntity(reason, ent, ent, PopupType.Medium);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        if (HasRadio(ent, line))
            Announce(ent, line, "wg-ipc-patch-notice-close");
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        _closing.Clear();
        var query = EntityQueryEnumerator<WGPatchThroughComponent>();
        while (query.MoveNext(out var uid, out var patch))
        {
            if (patch.Line is not { } line)
                continue;

            var host = new Entity<WGPatchThroughComponent>(uid, patch);
            if (FindEnd(host, line) is { } end)
                _closing.Add((host, end));
            else if (!_power.TryUse(uid, patch.Draw * (float) Interval.TotalSeconds))
                _closing.Add((host, WGPatchEnd.Power));
            else if (_timing.CurTime >= line.NextSign)
                ShowSign(host, line);
        }

        foreach (var (host, end) in _closing)
        {
            Close(host, end);
        }
    }

    private void ShowSign(Entity<WGPatchThroughComponent> ent, WGPatchLine line)
    {
        line.NextSign = _timing.CurTime + ent.Comp.SignInterval;
        _popup.PopupEntity(Loc.GetString("wg-ipc-patch-on-air", ("channel", _prototypes.Index(line.Channel).LocalizedName)), ent, PopupType.Medium);
    }

    private WGPatchEnd? FindEnd(Entity<WGPatchThroughComponent> ent, WGPatchLine line)
    {
        if (TerminatingOrDeleted(line.Guest) || _mobState.IsIncapacitated(line.Guest)
            || !_ready.IsReady(ent) || !_blocker.CanSpeak(ent))
            return WGPatchEnd.Out;

        if (!HasRadio(ent, line))
            return WGPatchEnd.Channel;

        if (!InReach(ent, line.Guest)
            || !_transform.InRange(Transform(ent).Coordinates, line.HostAt, ent.Comp.Slack)
            || !_transform.InRange(Transform(line.Guest).Coordinates, line.GuestAt, ent.Comp.Slack))
            return WGPatchEnd.Moved;

        return _timing.CurTime >= line.Until ? WGPatchEnd.Time : null;
    }

    private bool InReach(Entity<WGPatchThroughComponent> ent, EntityUid guest)
    {
        return !_container.IsEntityInContainer(ent)
               && _transform.InRange(ent.Owner, guest, ent.Comp.Range)
               && _interaction.InRangeUnobstructed(ent.Owner, guest, ent.Comp.Range);
    }

    /// <summary>The channels a line can go on now, with the radio each is on: the body's own first, then the headset's.</summary>
    private IEnumerable<(EntityUid Radio, ProtoId<RadioChannelPrototype> Channel)> Channels(Entity<WGPatchThroughComponent> ent)
    {
        if (TryComp<IntrinsicRadioTransmitterComponent>(ent, out var transmitter))
        {
            foreach (var channel in transmitter.Channels)
            {
                if (!ent.Comp.Private.Contains(channel))
                    yield return (ent.Owner, channel);
            }
        }

        if (!TryComp<WearingHeadsetComponent>(ent, out var worn) || !TryComp<HeadsetComponent>(worn.Headset, out var headset)
            || !headset.Enabled || !TryComp<EncryptionKeyHolderComponent>(worn.Headset, out var keys))
            yield break;

        foreach (var channel in keys.Channels)
        {
            if (!ent.Comp.Private.Contains(channel))
                yield return (worn.Headset, channel);
        }
    }

    /// <summary>The radio a line on this channel would go out by, or null.</summary>
    private EntityUid? FindRadio(Entity<WGPatchThroughComponent> ent, ProtoId<RadioChannelPrototype> channel)
    {
        foreach (var found in Channels(ent))
        {
            if (found.Channel == channel)
                return found.Radio;
        }

        return null;
    }

    /// <summary>Whether the machine still has the radio of its line, with the channel on it.</summary>
    private bool HasRadio(Entity<WGPatchThroughComponent> ent, WGPatchLine line)
    {
        return Channels(ent).Any(found => found.Radio == line.Radio && found.Channel == line.Channel);
    }

    private void OnShutdown(Entity<WGPatchThroughComponent> ent, ref ComponentShutdown args)
    {
        Close(ent, WGPatchEnd.Out);
    }

    /// <summary>A guest who is deleted, or changes bodies, leaves no line behind.</summary>
    private void OnGuestShutdown(Entity<WGPatchedThroughComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<WGPatchThroughComponent>(ent.Comp.Host, out var patch) && patch.Line?.Guest == ent.Owner)
            Close((ent.Comp.Host, patch), WGPatchEnd.Out);
    }

    #endregion

    #region Words

    /// <summary>Only what the guest says aloud goes out. A whisper, which is also how they use a radio of their own, doesn't.</summary>
    private void OnGuestSpoke(Entity<WGPatchedThroughComponent> ent, ref EntitySpokeEvent args)
    {
        if (_relaying || args.IsWhisper || args.Channel != null
            || !TryComp<WGPatchThroughComponent>(ent.Comp.Host, out var patch)
            || patch.Line is not { } line || line.Guest != ent.Owner
            || FindEnd((ent.Comp.Host, patch), line) != null)
            return;

        // A headset would blow up over these words. The machine's radio has no headset, so it only drops them.
        if (_punishment.WgIsPunished(args.Message))
        {
            _popup.PopupEntity(Loc.GetString("wg-ipc-patch-dropped"), ent, ent, PopupType.MediumCaution);
            return;
        }

        _relaying = true;
        try
        {
            _radio.SendRadioMessage(ent, args.Message, line.Channel, line.Radio, language: args.Language);
        }
        finally
        {
            _relaying = false;
        }
    }

    /// <summary>The name on a relayed line says who it came through, and the channel is named as it is for the machine.</summary>
    private void OnTransform(Entity<WGPatchRadioComponent> ent, ref RadioTransformMessageEvent args)
    {
        var host = ent.Comp.Host;
        if (CompOrNull<WGPatchThroughComponent>(host)?.Line is not { } line || args.MessageSource != line.Guest)
            return;

        args.Name = Loc.GetString("wg-ipc-patch-name", ("guest", args.Name), ("host", VoiceName(host)));
        args.WgChannelSource = host;
    }

    /// <summary>
    /// The speaker plays what others say on the channel, for the two at the line. Their own words aren't played back,
    /// whichever radio they came by.
    /// </summary>
    private void OnReceive(Entity<WGPatchRadioComponent> ent, ref RadioReceiveEvent args)
    {
        var host = ent.Comp.Host;
        if (CompOrNull<WGPatchThroughComponent>(host)?.Line is not { } line || args.Channel.ID != line.Channel.Id
            || args.RadioSource == ent.Owner || args.MessageSource == host || args.MessageSource == line.Guest
            || !_blocker.CanSpeak(host))
            return;

        var name = Loc.GetString("speech-name-relay", ("speaker", VoiceName(host)), ("originalName", VoiceName(args.MessageSource)));
        var words = args.WgWords.Text == null
            ? new WGStyledText(args.WgRawMessage ?? FormattedMessage.RemoveMarkupPermissive(args.OriginalChatMsg.Message))
            : args.WgWords;

        // Another machine's line may be sending these words, so its guard is put back as it was.
        var outer = _relaying;
        _relaying = true;
        try
        {
            _chat.WgPlayLine(host, name, words, args.Language);
        }
        finally
        {
            _relaying = outer;
        }
    }

    private string VoiceName(EntityUid uid)
    {
        var ev = new TransformSpeakerNameEvent(uid, Name(uid));
        RaiseLocalEvent(uid, ev);
        return ev.VoiceName;
    }

    #endregion

    private void OnExamined(Entity<WGPatchThroughComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Line is { } line)
            args.PushMarkup(Loc.GetString("wg-ipc-patch-examine", ("channel", _prototypes.Index(line.Channel).LocalizedName)));
    }

    private void OnGuestExamined(Entity<WGPatchedThroughComponent> ent, ref ExaminedEvent args)
    {
        if (TryComp<WGPatchThroughComponent>(ent.Comp.Host, out var patch) && patch.Line is { } line)
            args.PushMarkup(Loc.GetString("wg-ipc-patch-examine-guest", ("channel", _prototypes.Index(line.Channel).LocalizedName)));
    }
}
