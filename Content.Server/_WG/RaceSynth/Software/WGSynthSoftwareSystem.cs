using System.Linq;
using Content.Server.Preferences.Managers;
using Content.Server.Radio.EntitySystems;
using Content.Server._Mono.Persistence;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.Synthetics;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared._WG.Synthetics;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Preferences;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSynth.Software;

/// <summary>
/// The programs on the core of a Synth, an IPC or a Protogen: the library (here), what a running one costs (.Price) and does
/// (WGSynthProgramsSystem, WGBatchSystem, WGTwoHandsSystem), its place on the panel (.Panel) and copies over Trinary (.Trinary).
/// </summary>
public sealed partial class WGSynthSoftwareSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private PersistentProfileSystem _profiles = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGChassisPanelSystem _panel = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGSynthProgramsSystem _programs = default!;
    [Dependency] private WGSynthReadySystem _ready = default!;

    /// <summary>What a program's flag in the saved profile begins with; its prototype ID follows.</summary>
    public const string FlagPrefix = "WGSynthProgram:";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSynthCoreComponent, MapInitEvent>(OnCoreInit);
        SubscribeLocalEvent<WGSynthCoreComponent, OrganAddedToBodyEvent>(OnCoreAdded);
        SubscribeLocalEvent<WGSynthCoreComponent, OrganRemovedFromBodyEvent>(OnCoreRemoved);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<WGBiotypeAppliedEvent>(OnBiotypeApplied);

        SubscribeLocalEvent<WGSynthMemoryComponent, WGChassisRebootedEvent>(OnRebooted);
        SubscribeLocalEvent<WGSynthMemoryComponent, WGProgramLoadDoAfterEvent>(OnLoaded);
        SubscribeLocalEvent<WGSynthMemoryComponent, WGProgramReadDoAfterEvent>(OnRead);

        SubscribeLocalEvent<WGProgramStickComponent, ExaminedEvent>(OnStickExamined);
        SubscribeLocalEvent<WGProgramStickComponent, UseInHandEvent>(OnStickUsed);

        // From the chassis panel or the program window, whichever the body has. Each asks who sent it.
        SubscribeLocalEvent<WGSynthMemoryComponent, WGProgramLoadMessage>(OnLoadMessage);
        SubscribeLocalEvent<WGSynthMemoryComponent, WGProgramCloseMessage>(OnCloseMessage);
        SubscribeLocalEvent<WGSynthMemoryComponent, WGHeatLimbMessage>(OnHeatLimbMessage);
        SubscribeLocalEvent<WGSynthMemoryComponent, WGProgramOfferMessage>(OnOfferMessage);
        SubscribeLocalEvent<WGSynthMemoryComponent, WGProgramTakeMessage>(OnTakeMessage);
        SubscribeLocalEvent<WGSynthMemoryComponent, WGProgramStopMessage>(OnStopMessage);

        InitializePanel();
        InitializeTrinary();
    }

    #region Core

    private void OnCoreInit(Entity<WGSynthCoreComponent> ent, ref MapInitEvent args)
    {
        if (!ent.Comp.HasStarters)
            return;

        foreach (var program in _prototypes.EnumeratePrototypes<WGSynthProgramPrototype>())
        {
            if (program.Starter && !ent.Comp.Library.Contains(program.ID))
                ent.Comp.Library.Add(program.ID);
        }
    }

    /// <summary>A core only works in the body of a species made for it, not in any other with a synthetic biotype.</summary>
    private void OnCoreAdded(Entity<WGSynthCoreComponent> ent, ref OrganAddedToBodyEvent args)
    {
        if (!HasComp<WGProgramHostComponent>(args.Body))
            return;

        if (TryComp(args.Body, out WGSynthMemoryComponent? memory))
        {
            if (TryGetCore((args.Body, memory), out _))
                return;

            // The body was rebuilt round the old core, and what that one ran is still on it.
            Strip((args.Body, memory));
        }

        memory ??= AddComp<WGSynthMemoryComponent>(args.Body);
        memory.Core = ent;
        SetOwnWindow(args.Body, !_panel.IsSynthetic(args.Body));
    }

    private void OnCoreRemoved(Entity<WGSynthCoreComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        if (TerminatingOrDeleted(args.OldBody) || !TryComp(args.OldBody, out WGSynthMemoryComponent? memory) || memory.Core != ent.Owner)
        {
            ent.Comp.Active.Clear();
            return;
        }

        CloseAll((args.OldBody, memory), ent);
        SetOwnWindow(args.OldBody, false);
        RemComp(args.OldBody, memory);
    }

    /// <summary>A converted body has another core or none, and shows its programs in another place.</summary>
    private void OnBiotypeApplied(ref WGBiotypeAppliedEvent args)
    {
        if (TerminatingOrDeleted(args.Mob) || !TryComp(args.Mob, out WGSynthMemoryComponent? memory))
            return;

        var works = TryGetCore((args.Mob, memory), out _);
        SetOwnWindow(args.Mob, works && args.Biotype != WGBiotype.Synthetic);
        if (works)
            return;

        Strip((args.Mob, memory));
        RemComp(args.Mob, memory);
    }

    /// <summary>The core in a body.</summary>
    public bool TryGetCore(Entity<WGSynthMemoryComponent> body, out Entity<WGSynthCoreComponent> core)
    {
        core = default;
        if (!TryComp(body.Comp.Core, out WGSynthCoreComponent? comp) || CompOrNull<OrganComponent>(body.Comp.Core)?.Body != body.Owner)
            return false;

        core = (body.Comp.Core, comp);
        return true;
    }

    /// <summary>
    /// A core that starts the round with its player gets back what that character has found before. The character may be of
    /// another species now: a program its new body can't run stays in the library, and one without a core keeps them saved.
    /// </summary>
    private void OnSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        if (!TryComp(args.Mob, out WGSynthMemoryComponent? memory) || !TryGetCore((args.Mob, memory), out var core)
            || !_preferences.TryGetCachedPreferences(args.Player.UserId, out var preferences)
            || preferences.SelectedCharacter is not HumanoidCharacterProfile saved || saved.Name != args.Profile.Name)
            return;

        core.Comp.Player = args.Player.UserId;
        core.Comp.Slot = preferences.SelectedCharacterIndex;
        core.Comp.Character = saved.Name;
        foreach (var flag in saved.Flags)
        {
            if (!flag.StartsWith(FlagPrefix, StringComparison.Ordinal))
                continue;

            var id = flag.Substring(FlagPrefix.Length);
            if (_prototypes.HasIndex<WGSynthProgramPrototype>(id) && !core.Comp.Library.Contains(id))
                core.Comp.Library.Add(id);
        }
    }

    [Dependency] private Content.Server._WG.SideServer.WGSideServerManager _side = default!;

    /// <summary>Adds a program to a body's library, and to the saved character if the core is that player's own.</summary>
    public bool Learn(Entity<WGSynthMemoryComponent> body, ProtoId<WGSynthProgramPrototype> program)
    {
        // It couldn't be saved, and the stick would be gone.
        if (_side.IsSide || !TryGetCore(body, out var core) || core.Comp.Library.Contains(program))
            return false;

        core.Comp.Library.Add(program);
        if (core.Comp.Player is { } owner && TryComp<ActorComponent>(body, out var actor) && actor.PlayerSession.UserId == owner)
            _profiles.WgAddFlag(owner, core.Comp.Slot, core.Comp.Character, FlagPrefix + program.Id);

        Push(body);
        return true;
    }

    #endregion

    #region Memory

    private void OnRebooted(Entity<WGSynthMemoryComponent> ent, ref WGChassisRebootedEvent args)
    {
        if (TryGetCore(ent, out var core))
            CloseAll(ent, core);
    }

    /// <summary>Closes everything and drops what was loading or being copied. The library stays.</summary>
    private void CloseAll(Entity<WGSynthMemoryComponent> body, Entity<WGSynthCoreComponent> core)
    {
        StopLoading(body);
        StopTrade(body);
        foreach (var program in core.Comp.Active)
            EntityManager.RemoveComponents(body, _prototypes.Index(program).Components);

        core.Comp.Active.Clear();
        RefreshDraw(body, core);
    }

    /// <summary>Takes everything off a body whose core is gone without having been pulled.</summary>
    private void Strip(Entity<WGSynthMemoryComponent> body)
    {
        StopLoading(body);
        StopTrade(body);
        foreach (var program in _prototypes.EnumeratePrototypes<WGSynthProgramPrototype>())
            EntityManager.RemoveComponents(body, program.Components);

        SetPrice(body, 1f, 0f);
    }

    private void StopLoading(Entity<WGSynthMemoryComponent> body)
    {
        body.Comp.Loading = null;
        if (!TryComp<DoAfterComponent>(body, out var doAfters))
            return;

        foreach (var doAfter in doAfters.DoAfters.Values.ToArray())
        {
            if (doAfter.Args.Event is WGProgramLoadDoAfterEvent && !doAfter.Cancelled && !doAfter.Completed)
                _doAfter.Cancel(body, doAfter.Index, doAfters);
        }
    }

    public int UsedBlocks(WGSynthCoreComponent core) => core.Active.Sum(program => _prototypes.Index(program).Blocks);

    private void OnLoadMessage(Entity<WGSynthMemoryComponent> ent, ref WGProgramLoadMessage args)
    {
        if (args.Actor == ent.Owner)
            TryStartLoad(ent, args.Program);
    }

    private void OnCloseMessage(Entity<WGSynthMemoryComponent> ent, ref WGProgramCloseMessage args)
    {
        if (args.Actor == ent.Owner && !_ready.Refuses(ent))
            Close(ent, args.Program);
    }

    /// <summary>Begins to load a program from the library.</summary>
    public bool TryStartLoad(Entity<WGSynthMemoryComponent> body, string id)
    {
        if (_ready.Refuses(body) || !TryGetCore(body, out var core) || !CanLoad(body, core, id))
            return false;

        if (body.Comp.Loading != null)
        {
            _ready.Tell(body, "wg-software-busy");
            return false;
        }

        var args = new DoAfterArgs(EntityManager, body, core.Comp.LoadTime, new WGProgramLoadDoAfterEvent(id), body)
        {
            NeedHand = false,
            BreakOnMove = false,
            BreakOnDamage = false,
            MultiplyDelay = false,
        };

        body.Comp.Loading = id;
        body.Comp.LoadEnd = _timing.CurTime + core.Comp.LoadTime;
        var started = _doAfter.TryStartDoAfter(args);
        if (!started)
            body.Comp.Loading = null;

        Push(body);
        return started;
    }

    private bool CanLoad(EntityUid body, Entity<WGSynthCoreComponent> core, string id)
    {
        if (!core.Comp.Library.Contains(id) || core.Comp.Active.Contains(id) || !_prototypes.TryIndex<WGSynthProgramPrototype>(id, out var program))
            return false;

        if (Refusal(body, program) is { } refusal)
        {
            _ready.Tell(body, refusal.Reason);
            return false;
        }

        if (UsedBlocks(core) + program.Blocks <= core.Comp.Blocks)
            return true;

        _ready.Tell(body, "wg-software-full");
        return false;
    }

    private void OnLoaded(Entity<WGSynthMemoryComponent> ent, ref WGProgramLoadDoAfterEvent args)
    {
        ent.Comp.Loading = null;
        if (!args.Cancelled && !args.Handled)
            args.Handled = Run(ent, args.Program);

        Push(ent);
    }

    /// <summary>Puts a known program in memory at once.</summary>
    public bool Run(Entity<WGSynthMemoryComponent> body, string id)
    {
        if (!TryGetCore(body, out var core) || !CanLoad(body, core, id))
            return false;

        var program = _prototypes.Index<WGSynthProgramPrototype>(id);
        core.Comp.Active.Add(id);
        EntityManager.AddComponents(body, program.Components);
        _programs.Started(body);
        RefreshDraw(body, core);
        _popup.PopupEntity(Loc.GetString("wg-software-loaded", ("program", Loc.GetString(program.Name))), body, body);
        return true;
    }

    /// <summary>Takes a program out of memory.</summary>
    public bool Close(Entity<WGSynthMemoryComponent> body, string id)
    {
        if (!TryGetCore(body, out var core) || !core.Comp.Active.Remove(id))
            return false;

        var program = _prototypes.Index<WGSynthProgramPrototype>(id);
        EntityManager.RemoveComponents(body, program.Components);
        RefreshDraw(body, core);
        _popup.PopupEntity(Loc.GetString("wg-software-closed", ("program", Loc.GetString(program.Name))), body, body);
        Push(body);
        return true;
    }

    #endregion

    #region Sticks

    private void OnStickExamined(Entity<WGProgramStickComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !_prototypes.TryIndex(ent.Comp.Program, out var program))
            return;

        args.PushMarkup(Loc.GetString("wg-software-stick-examine", ("program", Loc.GetString(program.Name)), ("blocks", program.Blocks)));
        args.PushMarkup(Loc.GetString(program.Description));
    }

    private void OnStickUsed(Entity<WGProgramStickComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_side.IsSide)
        {
            _ready.Tell(args.User, "wg-side-only-main");
            return;
        }

        if (!TryComp(args.User, out WGSynthMemoryComponent? memory) || !TryGetCore((args.User, memory), out var core))
        {
            _ready.Tell(args.User, "wg-software-stick-no-core");
            return;
        }

        if (core.Comp.Library.Contains(ent.Comp.Program))
        {
            _ready.Tell(args.User, "wg-software-stick-known");
            return;
        }

        if (_ready.Refuses(args.User))
            return;

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.ReadTime, new WGProgramReadDoAfterEvent(), args.User, used: ent)
        {
            NeedHand = true,
            BreakOnMove = false,
            BreakOnDamage = true,
            MultiplyDelay = false,
        });
    }

    private void OnRead(Entity<WGSynthMemoryComponent> ent, ref WGProgramReadDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used || !TryComp(used, out WGProgramStickComponent? stick)
            || !Learn(ent, stick.Program))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-software-stick-read", ("program", NameOf(stick.Program))), ent, ent);

        var blank = SpawnAtPosition(stick.Blank, Transform(ent).Coordinates);
        Del(used);
        _hands.PickupOrDrop(ent, blank);
    }

    #endregion

    private string NameOf(ProtoId<WGSynthProgramPrototype> program) => Loc.GetString(_prototypes.Index(program).Name);
}
