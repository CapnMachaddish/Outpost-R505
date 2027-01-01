using Content.Shared._WG.RaceSynth.Software;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.WindowAccess;
using Content.Shared.Actions;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSynth.Software;

/// <summary>
/// Where the programs are managed: the FITTINGS tab of a chassis panel, or, on a body that has none, a window of their own
/// behind an action. Both show the same section and send the same messages.
/// </summary>
public sealed partial class WGSynthSoftwareSystem
{
    public static readonly EntProtoId ActionId = "WGActionPrograms";

    /// <summary>Client BUI class the window's key is registered with at runtime.</summary>
    private const string BoundUserInterface = "WGProgramsBoundUserInterface";

    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGWindowAccessSystem _access = default!;

    private void InitializePanel()
    {
        SubscribeLocalEvent<WGSynthMemoryComponent, WGChassisPanelBuildEvent>(OnBuildPanel);
        SubscribeLocalEvent<WGProgramActionComponent, WGOpenProgramsActionEvent>(OnOpenAction);

        Subs.BuiEvents<WGProgramActionComponent>(WGProgramsUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnWindowOpened);
            subs.Event<BoundUIClosedEvent>(OnWindowClosed);
        });
    }

    /// <summary>Gives a body the action and the window, or takes both away. Safe to repeat.</summary>
    private void SetOwnWindow(EntityUid body, bool on)
    {
        if (on)
        {
            var own = EnsureComp<WGProgramActionComponent>(body);
            if (own.Action is not { } existing || !Exists(existing))
            {
                own.Action = null;
                _actions.AddAction(body, ref own.Action, ActionId);
            }

            if (!_ui.HasUi(body, WGProgramsUiKey.Key))
                _ui.SetUi(body, WGProgramsUiKey.Key, new InterfaceData(BoundUserInterface));

            return;
        }

        if (!TryComp(body, out WGProgramActionComponent? action))
            return;

        _actions.RemoveAction(body, action.Action);
        _ui.CloseUi(body, WGProgramsUiKey.Key);
        RemComp<WGProgramWindowComponent>(body);
        RemComp(body, action);
    }

    private void OnOpenAction(Entity<WGProgramActionComponent> ent, ref WGOpenProgramsActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_ready.IsOut(ent))
            _ready.Tell(ent, "wg-synth-refuse-out");
        else
            _ui.OpenUi(ent.Owner, WGProgramsUiKey.Key, ent.Owner);
    }

    private void OnWindowOpened(Entity<WGProgramActionComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!_access.Admit(ent, args.UiKey, args.Actor, args.Actor == ent.Owner))
            return;

        EnsureComp<WGProgramWindowComponent>(ent);
        Push(ent);
    }

    private void OnWindowClosed(Entity<WGProgramActionComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.Actor == ent.Owner)
            RemComp<WGProgramWindowComponent>(ent);
    }

    /// <summary>Keeps the countdowns in open windows running, as the chassis panel does for its own.</summary>
    private void UpdateWindows()
    {
        var query = EntityQueryEnumerator<WGProgramWindowComponent, WGSynthMemoryComponent>();
        while (query.MoveNext(out var uid, out _, out var memory))
            PushWindow((uid, memory));
    }

    /// <summary>Sends the programs to wherever the body has them open.</summary>
    private void Push(EntityUid body)
    {
        _panel.PushState(body);
        if (HasComp<WGProgramWindowComponent>(body) && TryComp(body, out WGSynthMemoryComponent? memory))
            PushWindow((body, memory));
    }

    private void PushWindow(Entity<WGSynthMemoryComponent> body)
    {
        if (TryGetCore(body, out var core))
            _ui.SetUiState(body.Owner, WGProgramsUiKey.Key, new WGProgramsState(BuildEntry(body, core)));
    }

    private void OnBuildPanel(Entity<WGSynthMemoryComponent> ent, ref WGChassisPanelBuildEvent args)
    {
        if (TryGetCore(ent, out var core))
            args.Synth.Software = BuildEntry(ent, core);
    }

    /// <summary>Everything the section shows for this body, read fresh.</summary>
    public WGSoftwareEntry BuildEntry(Entity<WGSynthMemoryComponent> body, Entity<WGSynthCoreComponent> core)
    {
        var used = UsedBlocks(core);
        var entry = new WGSoftwareEntry
        {
            Blocks = core.Comp.Blocks,
            Used = used,
            Flesh = !HasComp<WGChassisComponent>(body),
            Linked = HasTrinary(body),
            Loading = body.Comp.Loading is { } loading ? NameOf(loading) : string.Empty,
            LoadLeft = (float) Math.Max(0, (body.Comp.LoadEnd - _timing.CurTime).TotalSeconds),
        };

        if (TryComp(body, out WGHeatRoutingComponent? routing))
            entry.HeatLimb = _programs.GetLimb((body, routing)) is { } limb ? Name(limb) : string.Empty;

        foreach (var id in core.Comp.Library)
        {
            if (!_prototypes.TryIndex(id, out var program))
                continue;

            var refusal = Refusal(body, program);
            entry.Programs.Add(new WGProgramEntry
            {
                Id = id,
                Name = Loc.GetString(program.Name),
                Description = Loc.GetString(program.Description),
                Blocks = program.Blocks,
                Running = core.Comp.Active.Contains(id),
                Fits = used + program.Blocks <= core.Comp.Blocks,
                Offered = body.Comp.Offer == id,
                Refusal = refusal is { } why ? Loc.GetString(why.Label) : string.Empty,
                RefusalTip = refusal is { } reason ? Loc.GetString(reason.Reason) : string.Empty,
            });
        }

        FillTrade(body, core, entry);
        return entry;
    }

    private void OnHeatLimbMessage(Entity<WGSynthMemoryComponent> ent, ref WGHeatLimbMessage args)
    {
        if (args.Actor != ent.Owner || !TryComp(ent, out WGHeatRoutingComponent? routing))
            return;

        _programs.NextLimb((ent, routing));
        Push(ent);
    }
}
