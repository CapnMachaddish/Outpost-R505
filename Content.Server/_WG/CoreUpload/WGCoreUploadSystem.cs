using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.RaceSynth;
using Content.Server._WG.Synthetics;
using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Server.PowerCell;
using Content.Server.Silicons.Laws;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared._WG.CoreUpload;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Actions;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.CoreUpload;

/// <summary>
/// Moves a machine person's mind into an empty AI core and back. The mind goes over to the brain that waits in the core, as a ghost
/// who takes the core's role does, and the body stays behind empty. This file moves the mind in, .Rules says who may, .Leave asks
/// the ship's owner, and .Home brings it back, by itself or because the core or the body is lost.
/// </summary>
public sealed partial class WGCoreUploadSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private LanguageSystem _languages = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private PowerCellSystem _powerCell = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedBodySystem _bodies = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private SiliconLawSystem _laws = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGAiCoreGhostRoleSystem _roles = default!;
    [Dependency] private WGAiRemoteLinkSystem _links = default!;
    [Dependency] private WGChassisPanelSystem _chassis = default!;
    [Dependency] private WGShipAccessSystem _access = default!;
    [Dependency] private WGSynthReadySystem _ready = default!;

    private static readonly SpriteSpecifier MoveIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/microchip.svg.192dpi.png"));

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCoreHostComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGCoreHostComponent, WGCoreMoveDoAfterEvent>(OnMoveDoAfter);
        InitializeLeave();
        InitializeHome();
    }

    private void OnGetVerbs(Entity<WGCoreHostComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        if (TryComp(ent, out WGCoreOccupiedComponent? occupied))
        {
            if (Transform(ent).GridUid is { } ship && _access.IsOwner(user, ship))
            {
                args.Verbs.Add(new InteractionVerb
                {
                    Text = Loc.GetString("wg-core-verb-send-home"),
                    Message = Loc.GetString("wg-core-verb-send-home-message"),
                    Icon = MoveIcon,
                    Act = () => SendHome(occupied.Brain, user),
                });
            }

            return;
        }

        if (ent.Comp.Barred || !IsMachine(user))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-core-verb-move"),
            Message = Loc.GetString("wg-core-verb-move-message", ("seconds", (int) ent.Comp.MoveTime.TotalSeconds)),
            Icon = MoveIcon,
            Act = () => TryStartMove(user, ent),
        });
    }

    /// <summary>Begins to move into a core, or asks the ship's owner first when they haven't given leave.</summary>
    public bool TryStartMove(EntityUid body, Entity<WGCoreHostComponent> core)
    {
        if (Refuses(body, core))
            return false;

        if (NeedsLeave(body, core, out var ship))
        {
            AskForLeave(body, ship);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, body, core.Comp.MoveTime, new WGCoreMoveDoAfterEvent(), core, target: core)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            MultiplyDelay = false,
        });
    }

    private void OnMoveDoAfter(Entity<WGCoreHostComponent> ent, ref WGCoreMoveDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        TryMove(args.User, ent);
    }

    /// <summary>Moves a mind into a core at once, if it still may.</summary>
    public bool TryMove(EntityUid body, Entity<WGCoreHostComponent> core)
    {
        if (Refuses(body, core))
            return false;

        if (NeedsLeave(body, core, out _))
        {
            _ready.Tell(body, "wg-core-refuse-leave");
            return false;
        }

        if (!_mind.TryGetMind(body, out var mindId, out var mind) || !TryGetBrain(core, out var brain))
            return false;

        // Asked while the body still has its ID card at hand.
        var owns = Transform(core).GridUid is { } ship && _access.IsOwner(body, ship);

        // Taken off first: a mind that finds the role there counts as a ghost who took it and is renamed.
        RemComp<GhostTakeoverAvailableComponent>(brain);
        RemComp<GhostRoleComponent>(brain);

        var comp = AddComp<WGCoreMindComponent>(brain);
        comp.Mind = mindId;
        comp.Core = core;
        comp.Body = body;
        comp.BodyBrain = BrainOf(body);
        comp.Name = Name(brain);
        AddComp<WGCoreOccupiedComponent>(core).Brain = brain;

        var name = Name(body);
        _metaData.SetEntityName(brain, name);
        _metaData.SetEntityName(core, name);
        BringLanguages(body, (brain, comp));
        BringKeys(body, (brain, comp));

        // An AI that owns its ship has no laws (ShipAi).
        if (owns)
        {
            comp.Laws = _laws.GetLaws(brain).Laws;
            _laws.SetLaws(new List<SiliconLaw>(), brain, silent: true);
        }

        var empty = AddComp<WGEmptyBodyComponent>(body);
        empty.Brain = brain;
        empty.Hunger = TryComp<HungerComponent>(body, out var hunger) ? _hunger.GetHunger(hunger) : null;
        empty.Thirst = CompOrNull<ThirstComponent>(body)?.CurrentThirst;
        _mind.TransferTo(mindId, brain, ghostCheckOverride: true, mind: mind);
        empty.ShowedMind = _mind.WgShowExamineInfo(body, false);
        if (!_buckle.IsBuckled(body) && !_standing.IsDown(body))
            empty.Downed = _standing.Down(body, dropHeldItems: false);

        // A cyborg with a link can be reached off the ship too, as one an AI drives.
        if (HasComp<AiRemoteControllerComponent>(body) && !HasComp<WGAiRemoteLinkComponent>(body))
        {
            _links.Link(brain, body);
            empty.Linked = true;
        }

        // It idles on, where a cyborg without a player would be switched off.
        if (HasComp<BorgChassisComponent>(body))
            _powerCell.SetDrawEnabled(body, !_mobState.IsIncapacitated(body) && _powerCell.HasDrawCharge(body));

        _actions.AddAction(brain, ref comp.Action, core.Comp.ActionId);
        _popup.PopupEntity(Loc.GetString("wg-core-moved-others", ("body", Identity.Entity(body, EntityManager))), body);
        _popup.PopupCursor(Loc.GetString("wg-core-moved"), brain, PopupType.Medium);
        _adminLog.Add(LogType.Mind, LogImpact.Medium,
            $"{ToPrettyString(brain):player} moved from the body {ToPrettyString(body):entity} into the AI core {ToPrettyString(core.Owner):core}");
        return true;
    }

    /// <summary>The brain that waits in a core.</summary>
    private bool TryGetBrain(EntityUid core, out EntityUid brain)
    {
        return _stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out brain);
    }

    /// <summary>What the mind goes with when it is taken out of a body: a cyborg's brain, or the organ in its place.</summary>
    private EntityUid? BrainOf(EntityUid body)
    {
        if (TryComp<BorgChassisComponent>(body, out var chassis))
            return chassis.BrainEntity;

        foreach (var (organ, _) in _bodies.GetBodyOrgans(body))
        {
            if (HasComp<BrainComponent>(organ))
                return organ;
        }

        return null;
    }

    /// <summary>The core sends and hears on the encryption keys built into the body, besides its own channels.</summary>
    private void BringKeys(EntityUid body, Entity<WGCoreMindComponent> brain)
    {
        if (!TryComp<EncryptionKeyHolderComponent>(body, out var keys) || keys.Channels.Count == 0)
            return;

        if (TryComp<IntrinsicRadioTransmitterComponent>(brain, out var transmitter))
        {
            foreach (var channel in keys.Channels)
            {
                if (transmitter.Channels.Add(channel))
                    brain.Comp.KeysSent.Add(channel);
            }
        }

        if (TryComp<ActiveRadioComponent>(brain, out var receiver))
        {
            foreach (var channel in keys.Channels)
            {
                if (receiver.Channels.Add(channel))
                    brain.Comp.KeysHeard.Add(channel);
            }
        }

        if (brain.Comp.KeysSent.Count == 0)
            return;

        var listed = EnsureComp<WGCoreKeysComponent>(brain);
        listed.Channels = brain.Comp.KeysSent.Select(channel => channel.Id).ToHashSet();
        Dirty(brain, listed);
    }

    /// <summary>The core speaks and understands what its new mind does, besides its own languages.</summary>
    private void BringLanguages(EntityUid body, Entity<WGCoreMindComponent> brain)
    {
        if (!TryComp<LanguageKnowledgeComponent>(body, out var known))
            return;

        var own = CompOrNull<LanguageKnowledgeComponent>(brain);
        brain.Comp.Spoken = known.SpokenLanguages.Where(language => own?.SpokenLanguages.Contains(language) != true).ToList();
        brain.Comp.Understood = known.UnderstoodLanguages.Where(language => own?.UnderstoodLanguages.Contains(language) != true).ToList();
        foreach (var language in brain.Comp.Spoken)
            _languages.AddLanguage(brain, language, addUnderstood: false);

        foreach (var language in brain.Comp.Understood)
            _languages.AddLanguage(brain, language, addSpoken: false);

        if (TryComp<LanguageSpeakerComponent>(body, out var speaker))
            _languages.SetLanguage(brain.Owner, new ProtoId<LanguagePrototype>(speaker.CurrentLanguage));
    }
}
