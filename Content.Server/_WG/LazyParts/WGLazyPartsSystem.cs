using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Cargo.Systems;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Server.Stack;
using Content.Shared._WG.LazyParts;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Containers;
using Content.Shared.Stacks;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.LazyParts;

/// <summary>
/// Raised on a machine, door or computer for each part made in it after having waited as data. Whatever marks everything
/// aboard a ship or inside a thing once (company property, a crew's belongings) passes the owner's mark on to the part here.
/// </summary>
[ByRefEvent]
public readonly record struct WGPartMadeEvent(EntityUid Part);

/// <summary>
/// Leaves the parts of machines, doors and computers as data at map init and makes them the first time something asks:
/// taking the thing apart, an RPED, a refit, a drydock. Upgrades and prices are worked out from the prototypes.
/// </summary>
public sealed partial class WGLazyPartsSystem : SharedWGLazyPartsSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private StackSystem _stacks = default!;

    private bool _machinesWait;
    private bool _boardsWait;

    /// <summary>What a machine is built with, by its board and part overrides; null for one that can't wait.</summary>
    private readonly Dictionary<string, Kit?> _kits = new();

    /// <summary>What one untouched part sells for, by prototype and stack size.</summary>
    private readonly Dictionary<(string Proto, int? Count), double> _prices = new();

    /// <summary>A one-board list for each computer board, in the form a container fill has.</summary>
    private readonly Dictionary<string, List<string>> _computerBoards = new();

    /// <summary>The pieces of a machine in the order it is built with, and those that are upgradeable parts.</summary>
    private sealed class Kit
    {
        public readonly List<Piece> Pieces = new();
        public readonly List<MachinePartState> Parts = new();
    }

    /// <summary>One entity in a machine. The count is set for a stack of material only.</summary>
    private readonly record struct Piece(string Container, string Proto, int? Count);

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGLazyPartsCVars.Machines, value => _machinesWait = value, true);
        Subs.CVar(_cfg, WGLazyPartsCVars.Boards, value => _boardsWait = value, true);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _kits.Clear();
        _prices.Clear();
    }

    /// <summary>Whether a map init leaves this machine's board and parts as data. False when they have to be made.</summary>
    public bool TryLeaveParts(Entity<MachineComponent> machine)
    {
        // Already waiting when a saved machine goes through map init again.
        if (HasComp<WGUnmadePartsComponent>(machine))
            return true;

        if (!_machinesWait
            || machine.Comp.BoardContainer.ContainedEntities.Count > 0
            || machine.Comp.PartContainer.ContainedEntities.Count > 0
            || GetKit(machine.Comp) == null)
            return false;

        AddComp<WGUnmadePartsComponent>(machine);
        return true;
    }

    /// <inheritdoc/>
    public override bool TryLeaveFill(EntityUid uid, ContainerFillComponent fill, BaseContainer container)
    {
        if (container.ID != BoardContainer)
            return false;

        if (HasComp<WGUnmadeBoardComponent>(uid))
            return true;

        // Clients read the fill off the prototype, so one changed on the entity is made at once.
        if (!_boardsWait
            || container is not Container
            || container.ContainedEntities.Count > 0
            || !fill.Containers.TryGetValue(container.ID, out var boards)
            || boards.Count == 0
            || Prototype(uid) is not { } proto
            || !proto.TryComp<ContainerFillComponent>(out var stock, Factory)
            || !stock.Containers.TryGetValue(container.ID, out var stockBoards)
            || !stockBoards.SequenceEqual(boards)
            || !boards.All(board => _prototypes.HasIndex<EntityPrototype>(board)))
            return false;

        AddComp<WGUnmadeBoardComponent>(uid);
        return true;
    }

    /// <summary>Whether a map init leaves this computer's board as data.</summary>
    public bool TryLeaveBoard(Entity<ComputerComponent> computer)
    {
        if (HasComp<WGUnmadeBoardComponent>(computer))
            return true;

        if (!_boardsWait
            || computer.Comp.BoardPrototype is not { } board
            || !_prototypes.HasIndex<EntityPrototype>(board))
            return false;

        AddComp<WGUnmadeBoardComponent>(computer);
        return true;
    }

    /// <inheritdoc/>
    public override void Make(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return;

        // The marker goes first: whatever the new parts set off may ask for them.
        if (RemComp<WGUnmadePartsComponent>(uid) && TryComp(uid, out MachineComponent? machine))
        {
            if (GetKit(machine) is { } kit)
            {
                foreach (var piece in kit.Pieces)
                {
                    MakePart(uid, piece.Container, piece.Proto, piece.Count);
                }
            }
            else
            {
                Log.Error($"Couldn't tell what {ToPrettyString(uid)} is built with; it has no parts.");
            }
        }

        if (!TryGetWaitingBoards(uid, BoardContainer, out var boards))
            return;

        RemComp<WGUnmadeBoardComponent>(uid);
        foreach (var board in boards)
        {
            MakePart(uid, BoardContainer, board, null);
        }
    }

    /// <summary>Makes the parts of everything on a grid, for something that is about to look at every item there.</summary>
    public void MakeAll(EntityUid grid)
    {
        var waiting = new List<EntityUid>();
        var machines = AllEntityQuery<WGUnmadePartsComponent, TransformComponent>();
        while (machines.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                waiting.Add(uid);
        }

        var boards = AllEntityQuery<WGUnmadeBoardComponent, TransformComponent>();
        while (boards.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                waiting.Add(uid);
        }

        foreach (var uid in waiting)
        {
            Make(uid);
        }
    }

    /// <summary>Makes one part inside its owner, and tells the owner so that it can pass on whatever marks it carries.</summary>
    private void MakePart(EntityUid uid, string container, string proto, int? count)
    {
        if (!TrySpawnInContainer(proto, uid, container, out var part))
        {
            Log.Error($"Couldn't put {proto} in the {container} of {ToPrettyString(uid)}.");
            return;
        }

        if (count is { } amount)
            _stacks.SetCount(part.Value, amount);

        var made = new WGPartMadeEvent(part.Value);
        RaiseLocalEvent(uid, ref made);
    }

    /// <inheritdoc/>
    public override bool Waits(EntityUid uid, string container)
    {
        if (container is not (MachineFrameComponent.BoardContainerName or MachineFrameComponent.PartContainerName))
            return base.Waits(uid, container);

        return TryGetUnmade(uid, out var kit) && kit.Pieces.Any(piece => piece.Container == container);
    }

    /// <inheritdoc/>
    public override bool TryGetWaitingBoards(EntityUid uid, string container, [NotNullWhen(true)] out List<string>? boards)
    {
        if (base.TryGetWaitingBoards(uid, container, out boards))
            return true;

        if (container != BoardContainer
            || !HasComp<WGUnmadeBoardComponent>(uid)
            || !TryComp(uid, out ComputerComponent? computer)
            || computer.BoardPrototype is not { } board)
            return false;

        if (!_computerBoards.TryGetValue(board, out boards))
            _computerBoards[board] = boards = new List<string> { board };

        return true;
    }

    /// <summary>The upgradeable parts of a machine whose parts were never made, read from their prototypes.</summary>
    public bool TryGetUnmadeParts(EntityUid uid, [NotNullWhen(true)] out List<MachinePartState>? parts)
    {
        parts = TryGetUnmade(uid, out var kit) ? new List<MachinePartState>(kit.Parts) : null;
        return parts != null;
    }

    /// <summary>
    /// Adds what the unmade parts in a container sell for to a price, one at a time and in the order they would be in,
    /// so the sum comes out the same as with the parts made.
    /// </summary>
    public double AddUnmadePrice(EntityUid uid, string container, double price)
    {
        if (container is MachineFrameComponent.BoardContainerName or MachineFrameComponent.PartContainerName)
        {
            if (!TryGetUnmade(uid, out var kit))
                return price;

            foreach (var piece in kit.Pieces)
            {
                if (piece.Container == container)
                    price += PriceOf(piece.Proto, piece.Count);
            }
        }
        else if (TryGetWaitingBoards(uid, container, out var boards))
        {
            foreach (var board in boards)
            {
                price += PriceOf(board, null);
            }
        }

        return price;
    }

    private bool TryGetUnmade(EntityUid uid, [NotNullWhen(true)] out Kit? kit)
    {
        kit = null;
        if (!HasComp<WGUnmadePartsComponent>(uid) || !TryComp(uid, out MachineComponent? machine))
            return false;

        kit = GetKit(machine);
        return kit != null;
    }

    /// <summary>Appraises one part by making it off any map, once for each kind.</summary>
    private double PriceOf(string proto, int? count)
    {
        if (_prices.TryGetValue((proto, count), out var price))
            return price;

        var sample = Spawn(proto, MapCoordinates.Nullspace);
        if (count is { } amount)
            _stacks.SetCount(sample, amount);

        price = _pricing.GetPrice(sample);
        Del(sample);
        _prices[(proto, count)] = price;
        return price;
    }

    private Kit? GetKit(MachineComponent machine)
    {
        if (machine.Board is not { } board || string.IsNullOrEmpty(board.Id))
            return null;

        var key = board.Id;
        foreach (var (type, part) in machine.PartOverrides)
        {
            key += $"|{type.Id}={part.Id}";
        }

        if (!_kits.TryGetValue(key, out var kit))
            _kits[key] = kit = BuildKit(board.Id, machine);

        return kit;
    }

    /// <summary>Lists what ConstructionSystem.CreateBoardAndStockParts makes, in its order. Null when a prototype is wrong.</summary>
    private Kit? BuildKit(string boardId, MachineComponent machine)
    {
        var kit = new Kit();
        if (!TryAddPiece(kit, MachineFrameComponent.BoardContainerName, boardId)
            || !_prototypes.TryIndex<EntityPrototype>(boardId, out var boardProto)
            || !boardProto.TryComp<MachineBoardComponent>(out var board, Factory))
            return null;

        foreach (var (type, amount) in board.StackRequirements)
        {
            if (!_prototypes.TryIndex(type, out var stack)
                || !TryAddPiece(kit, MachineFrameComponent.PartContainerName, stack.Spawn, amount))
                return null;
        }

        foreach (var info in board.ComponentRequirements.Values)
        {
            if (!TryAddPieces(kit, info.DefaultPrototype, info.Amount))
                return null;
        }

        foreach (var info in board.TagRequirements.Values)
        {
            if (!TryAddPieces(kit, info.DefaultPrototype, info.Amount))
                return null;
        }

        foreach (var (type, amount) in board.Requirements)
        {
            EntProtoId part;
            if (machine.PartOverrides.TryGetValue(type, out var overridden))
                part = overridden;
            else if (_prototypes.TryIndex(type, out var stock))
                part = stock.StockPartPrototype;
            else
                return null;

            if (!TryAddPieces(kit, part, amount))
                return null;
        }

        return kit;
    }

    private bool TryAddPieces(Kit kit, string proto, int amount)
    {
        for (var i = 0; i < amount; i++)
        {
            if (!TryAddPiece(kit, MachineFrameComponent.PartContainerName, proto))
                return false;
        }

        return true;
    }

    private bool TryAddPiece(Kit kit, string container, string proto, int? count = null)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(proto, out var entity))
            return false;

        kit.Pieces.Add(new Piece(container, proto, count));
        if (container != MachineFrameComponent.PartContainerName || !entity.TryComp<MachinePartComponent>(out var part, Factory))
            return true;

        // The prototype can't tell the size of a stack that is set by hand.
        if (count != null)
            return false;

        entity.TryComp<StackComponent>(out var stack, Factory);
        kit.Parts.Add(new MachinePartState { Part = part, Stack = stack });
        return true;
    }
}
