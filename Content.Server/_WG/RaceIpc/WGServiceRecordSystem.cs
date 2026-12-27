using System.Linq;
using Content.Server._WG.Headshot;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.Synthetics;
using Content.Server.GameTicking;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Surgery;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceIpc;

/// <summary>
/// A machine person's logbook: its last repairs, and the full service someone else gives it with a multitool, cable and
/// welding fuel. The service leaves a tag with their name. Under a fresh one overclocking heats a chassis more slowly. A
/// body of flesh has its visor and instruments serviced instead, with its face uncovered, and gives readings more often.
/// </summary>
public sealed partial class WGServiceRecordSystem : EntitySystem
{
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private HeadshotSystem _headshot = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private WGChassisPanelSystem _panel = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private const string ToolQuality = "Pulsing";
    private const string ListIcon = "/Textures/_WG/FontAwesome/Solid/clipboard-list.svg.192dpi.png";

    private static readonly SpriteSpecifier ServiceIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/screwdriver-wrench.svg.192dpi.png"));

    private static readonly SoundSpecifier DoneSound = new SoundPathSpecifier("/Audio/Items/ratchet.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGServiceRecordComponent, WGChassisRepairedEvent>(OnRepaired);
        SubscribeLocalEvent<WGServiceRecordComponent, WGOverclockHeatEvent>(OnOverclockHeat);
        SubscribeLocalEvent<WGServiceRecordComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGServiceRecordComponent, GetVerbsEvent<ExamineVerb>>(OnGetExamineVerbs);
        SubscribeLocalEvent<WGServiceRecordComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGServiceRecordComponent, DoAfterAttemptEvent<WGFullServiceDoAfterEvent>>(OnServiceAttempt);
        SubscribeLocalEvent<WGServiceRecordComponent, WGFullServiceDoAfterEvent>(OnServiced);
        SubscribeLocalEvent<WGServiceRecordComponent, WGBiotypeAppliedEvent>(OnNewBody);
        SubscribeLocalEvent<WGServiceRecordComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGServiceMechanicComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGServiceTagPartComponent, PartDamageAppliedEvent>(OnTorsoHit);
    }

    #region The list

    private void OnRepaired(Entity<WGServiceRecordComponent> ent, ref WGChassisRepairedEvent args)
    {
        // Gauze on the flesh around the machine parts is no repair. A cable coil on the parts is.
        if (args.Kind == WGChassisRepair.Treated && !_panel.IsSynthetic(ent) && !HasComp<WolfmedServoKitComponent>(args.Subject))
            return;

        Record(ent, args.Kind, Name(args.Subject), args.User);
    }

    private void Record(Entity<WGServiceRecordComponent> ent, WGChassisRepair? kind, string subject, EntityUid user)
    {
        var by = user == ent.Owner ? null : Identity.Name(user, EntityManager);
        var now = _ticker.RoundDuration();
        var entries = ent.Comp.Entries;
        if (entries.Count > 0 && entries[^1] is { } last
            && last.Kind == kind && last.Subject == subject && last.By == by && now - last.At < ent.Comp.MergeWithin)
        {
            last.At = now;
            return;
        }

        entries.Add(new WGServiceEntry { Kind = kind, Subject = subject, By = by, At = now });
        if (entries.Count > ent.Comp.MaxEntries)
            entries.RemoveAt(0);
    }

    /// <summary>The list as it reads, newest first.</summary>
    public FormattedMessage GetList(Entity<WGServiceRecordComponent> ent)
    {
        var message = new FormattedMessage();
        message.AddMarkupPermissive(Loc.GetString("wg-ipc-service-list-title"));
        if (ent.Comp.Entries.Count == 0)
        {
            message.PushNewline();
            message.AddMarkupPermissive(Loc.GetString("wg-ipc-service-list-empty"));
        }

        foreach (var entry in ent.Comp.Entries.AsEnumerable().Reverse())
        {
            var what = entry.Kind is { } kind
                ? Loc.GetString($"wg-ipc-service-entry-{kind.ToString().ToLowerInvariant()}", ("subject", FormattedMessage.EscapeText(entry.Subject)))
                : Loc.GetString("wg-ipc-service-entry-service");
            var by = entry.By == null ? Loc.GetString("wg-ipc-service-entry-self") : FormattedMessage.EscapeText(entry.By);
            message.PushNewline();
            message.AddMarkupPermissive(Loc.GetString("wg-ipc-service-entry", ("time", Clock(entry.At)), ("what", what), ("by", by)));
        }

        return message;
    }

    private void OnGetExamineVerbs(Entity<WGServiceRecordComponent> ent, ref GetVerbsEvent<ExamineVerb> args)
    {
        if (IsReadable(ent, args.User) && _examine.IsInDetailsRange(args.User, ent))
            _examine.AddDetailedExamineVerb(args, ent.Comp, GetList(ent), Loc.GetString("wg-ipc-service-list-verb"), ListIcon,
                Loc.GetString("wg-ipc-service-list-verb-desc"));
    }

    private void OnExamined(Entity<WGServiceRecordComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !IsReadable(ent, args.Examiner) || FreshTag(ent) is not { } tag)
            return;

        args.PushMarkup(Loc.GetString("wg-ipc-service-tag-examine",
            ("by", FormattedMessage.EscapeText(tag.By)),
            ("time", Clock(tag.At)),
            ("minutes", (int) Math.Ceiling((tag.Until - _timing.CurTime).TotalMinutes))));
    }

    /// <summary>A hidden face hides the logbook too, since few races have one.</summary>
    private bool IsReadable(EntityUid chassis, EntityUid reader)
    {
        return chassis == reader || _headshot.IsFaceVisible(chassis);
    }

    private static string Clock(TimeSpan time)
    {
        return time.ToString("hh\\:mm");
    }

    #endregion

    #region The service

    private void OnGetVerbs(Entity<WGServiceRecordComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.User == ent.Owner
            || args.Using is not { } tool || !_tools.HasQuality(tool, ToolQuality) || !IsOpen(ent))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-ipc-service-verb"),
            Message = Loc.GetString("wg-ipc-service-verb-desc"),
            Icon = ServiceIcon,
            Act = () => TryOffer(ent, user, tool),
        });
    }

    /// <summary>Whether a mechanic can get at what is serviced: the open chest, or the bare visor of a body of flesh.</summary>
    private bool IsOpen(EntityUid body)
    {
        return _panel.IsSynthetic(body) ? CompOrNull<WGChassisComponent>(body)?.BayOpen == true : _headshot.IsFaceVisible(body);
    }

    /// <summary>Asks someone whether they want a full service from this mechanic.</summary>
    public bool TryOffer(Entity<WGServiceRecordComponent> ent, EntityUid user, EntityUid tool)
    {
        if (Refusal(ent, user, tool) is { } reason)
        {
            _popup.PopupEntity(reason, ent, user);
            return false;
        }

        var chassisName = Identity.Entity(ent, EntityManager);
        if (!_ask.TryAsk(user, ent, ent.Comp.Alert, ent.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-ipc-service-asked", ("target", chassisName)), ent, user);
            return false;
        }

        // One offer at a time: a mechanic has one tag to give.
        var mechanic = EnsureComp<WGServiceMechanicComponent>(user);
        if (mechanic.Chassis != ent.Owner && TryComp<WGServiceRecordComponent>(mechanic.Chassis, out var other))
            _ask.TryWithdraw(user, mechanic.Chassis, other.Alert);

        mechanic.Chassis = ent;
        mechanic.Tool = tool;
        _popup.PopupEntity(Loc.GetString("wg-ipc-service-offer-user", ("target", chassisName)), ent, user);
        _popup.PopupEntity(Loc.GetString("wg-ipc-service-offer-target", ("user", Identity.Entity(user, EntityManager))), ent, ent, PopupType.Medium);
        return true;
    }

    private void OnAccepted(Entity<WGServiceMechanicComponent> ent, ref WGAskAcceptedEvent args)
    {
        var tool = ent.Comp.Tool;
        if (args.Asked != ent.Comp.Chassis || !TryComp<WGServiceRecordComponent>(args.Asked, out var record) || args.Alert != record.Alert)
            return;

        RemComp<WGServiceMechanicComponent>(ent);
        var chassis = args.Asked;
        if (Refusal((chassis, record), ent, tool) is { } reason)
        {
            _popup.PopupEntity(reason, chassis, ent);
            return;
        }

        var service = new DoAfterArgs(EntityManager, ent, record.ServiceTime, new WGFullServiceDoAfterEvent(), chassis, chassis, tool)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
            AttemptFrequency = AttemptFrequency.EveryTick,
        };
        if (_doAfter.TryStartDoAfter(service))
            _popup.PopupEntity(Loc.GetString("wg-ipc-service-start", ("user", Identity.Entity(ent, EntityManager))), chassis, chassis);
    }

    /// <summary>Why this service can't start, or null.</summary>
    private string? Refusal(Entity<WGServiceRecordComponent> ent, EntityUid user, EntityUid tool)
    {
        if (user == ent.Owner)
            return Loc.GetString("wg-ipc-service-refuse-self");

        if (!IsOpen(ent))
            return Loc.GetString(_panel.IsSynthetic(ent) ? "wg-ipc-service-refuse-closed" : "wg-ipc-service-refuse-covered");

        if (TerminatingOrDeleted(tool) || !_tools.HasQuality(tool, ToolQuality))
            return Loc.GetString("wg-ipc-service-refuse-tool");

        if (!_interaction.InRangeUnobstructed(user, ent.Owner))
            return Loc.GetString("wg-ipc-service-refuse-far");

        return FindSupplies(ent, user) == null
            ? Loc.GetString("wg-ipc-service-refuse-supplies", ("cable", ent.Comp.CableCost), ("fuel", ent.Comp.FuelCost))
            : null;
    }

    private void OnServiceAttempt(Entity<WGServiceRecordComponent> ent, ref DoAfterAttemptEvent<WGFullServiceDoAfterEvent> args)
    {
        if (!IsOpen(ent))
            args.Cancel();
    }

    private void OnServiced(Entity<WGServiceRecordComponent> ent, ref WGFullServiceDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } tool)
            return;

        args.Handled = true;
        if (Refusal(ent, args.User, tool) is { } reason)
        {
            _popup.PopupEntity(reason, ent, args.User);
            return;
        }

        if (FindSupplies(ent, args.User) is not { } supplies || !_stacks.Use(supplies.Cable, ent.Comp.CableCost))
            return;

        var welder = Comp<WelderComponent>(supplies.Welder);
        if (_solutions.TryGetSolution(supplies.Welder, welder.FuelSolutionName, out var fuel, out _))
            _solutions.RemoveReagent(fuel.Value, welder.FuelReagent.Id, ent.Comp.FuelCost);

        Record(ent, null, string.Empty, args.User);
        PutTag(ent, Identity.Name(args.User, EntityManager));
        _audio.PlayPvs(DoneSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-ipc-service-done-user", ("target", Identity.Entity(ent, EntityManager))), ent, args.User);
        _popup.PopupEntity(Loc.GetString(_panel.IsSynthetic(ent) ? "wg-ipc-service-done-target" : "wg-ipc-service-done-visor"), ent, ent, PopupType.Medium);
    }

    /// <summary>Enough cable and a welder with enough fuel, in the mechanic's hands, on them, or in a bag or belt they wear.</summary>
    private (EntityUid Cable, EntityUid Welder)? FindSupplies(Entity<WGServiceRecordComponent> ent, EntityUid user)
    {
        EntityUid? cable = null;
        EntityUid? welder = null;
        foreach (var item in Carried(user))
        {
            if (cable == null && TryComp<StackComponent>(item, out var stack) && stack.Count >= ent.Comp.CableCost
                && ent.Comp.Cables.Any(kind => kind.Id == stack.StackTypeId))
                cable = item;

            if (welder == null && TryComp<WelderComponent>(item, out var comp) && _tools.HasQuality(item, "Welding")
                && _tools.GetWelderFuelAndCapacity(item, comp).fuel >= ent.Comp.FuelCost)
                welder = item;
        }

        return cable is { } coil && welder is { } torch ? (coil, torch) : null;
    }

    private IEnumerable<EntityUid> Carried(EntityUid user)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(user))
        {
            yield return item;
            if (!TryComp<StorageComponent>(item, out var storage))
                continue;

            foreach (var stored in storage.Container.ContainedEntities)
            {
                yield return stored;
            }
        }
    }

    #endregion

    #region The tag

    /// <summary>Hangs a fresh tag on the torso, in place of any older one.</summary>
    public void PutTag(Entity<WGServiceRecordComponent> ent, string by)
    {
        ent.Comp.Tag = new WGServiceTag(by, _ticker.RoundDuration(), _timing.CurTime + ent.Comp.TagTime);
        foreach (var (torso, _) in _body.GetBodyChildrenOfType(ent, BodyPartType.Torso))
        {
            EnsureComp<WGServiceTagPartComponent>(torso).Chassis = ent;
        }
    }

    /// <summary>The tag, while it still counts.</summary>
    public WGServiceTag? FreshTag(Entity<WGServiceRecordComponent> ent)
    {
        return ent.Comp.Tag is { } tag && _timing.CurTime < tag.Until ? tag : null;
    }

    /// <summary>What a body's wait between readings is multiplied by now.</summary>
    public float ReadingWait(EntityUid body)
    {
        return TryComp<WGServiceRecordComponent>(body, out var record) && !_panel.IsSynthetic(body) && FreshTag((body, record)) != null
            ? record.TagReadingWait
            : 1f;
    }

    private void OnTorsoHit(Entity<WGServiceTagPartComponent> ent, ref PartDamageAppliedEvent args)
    {
        if (!TryComp<WGServiceRecordComponent>(ent.Comp.Chassis, out var record)
            || !args.InterruptsDoAfters
            || DamageSpecifier.GetPositive(args.Total).GetTotal() < record.TagBreaksAt)
            return;

        var chassis = ent.Comp.Chassis;
        var fresh = FreshTag((chassis, record)) != null;
        record.Tag = null;
        RemCompDeferred<WGServiceTagPartComponent>(ent);
        if (fresh)
            _popup.PopupEntity(Loc.GetString("wg-ipc-service-tag-lost"), chassis, chassis, PopupType.MediumCaution);
    }

    private void OnOverclockHeat(Entity<WGServiceRecordComponent> ent, ref WGOverclockHeatEvent args)
    {
        if (FreshTag(ent) != null)
            args.Heat *= ent.Comp.TagHeat;
    }

    /// <summary>A body of the other biotype is made of other parts, which nobody has worked on.</summary>
    private void OnNewBody(Entity<WGServiceRecordComponent> ent, ref WGBiotypeAppliedEvent args)
    {
        ent.Comp.Entries.Clear();
        ent.Comp.Tag = null;
    }

    private void OnShutdown(Entity<WGServiceRecordComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        foreach (var (torso, _) in _body.GetBodyChildrenOfType(ent, BodyPartType.Torso))
        {
            RemComp<WGServiceTagPartComponent>(torso);
        }
    }

    #endregion
}
