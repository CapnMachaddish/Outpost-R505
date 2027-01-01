using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.Lathe;
using Content.Server.Materials;
using Content.Server.Stack;
using Content.Shared._WG.RaceDwarf;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDwarf;

/// <summary>
/// Working a forge by hand. A verb on the forge puts metal on it, which then glows and dulls on a schedule only the server
/// makes. Each use of the hammer on the forge is judged here, by the server's clock, once for every glow.
/// </summary>
public sealed partial class WGForgeWorkSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private WGDwarfReadySystem _ready = default!;
    [Dependency] private WGMakersMarkSystem _marks = default!;

    private static readonly ProtoId<ToolQualityPrototype> Hammering = "Hammering";
    private static readonly SoundSpecifier HitSound = new SoundPathSpecifier("/Audio/Effects/clang.ogg");
    private static readonly SoundSpecifier MissSound = new SoundPathSpecifier("/Audio/Effects/metal_thud1.ogg");

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSmithComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGForgeComponent, InteractUsingEvent>(OnInteractUsing,
            before: new[] { typeof(ActivatableUISystem), typeof(LatheSupplySystem), typeof(MaterialStorageSystem) });
        SubscribeLocalEvent<WGForgedGoodComponent, ExaminedEvent>(OnExamined);
    }

    private void OnGetVerbs(Entity<WGSmithComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !TryComp<WGForgeComponent>(args.Target, out var forge))
            return;

        Entity<WGForgeComponent> target = (args.Target, forge);
        var category = new VerbCategory("wg-dwarf-forge-category", null);
        foreach (var good in _proto.EnumeratePrototypes<WGForgeGoodPrototype>().OrderBy(good => good.ID))
        {
            args.Verbs.Add(new InnateVerb
            {
                Act = () => TryStart(ent, target, good),
                Category = category,
                Text = Loc.GetString("wg-dwarf-forge-verb",
                    ("good", _proto.Index(good.Result).Name),
                    ("amount", good.Amount),
                    ("metal", Loc.GetString(good.MetalName))),
            });
        }
    }

    /// <summary>Puts metal from the smith's hand on the forge, or says why not.</summary>
    public bool TryStart(Entity<WGSmithComponent> ent, Entity<WGForgeComponent> forge, WGForgeGoodPrototype good)
    {
        if (TerminatingOrDeleted(forge) || _ready.Refuses(ent))
            return false;

        if (IsHot(forge.Comp.Piece) || IsHot(ent.Comp.Piece))
        {
            _ready.Tell(ent, "wg-dwarf-forge-busy");
            return false;
        }

        if (!_transform.InRange(ent.Owner, forge.Owner, ent.Comp.Reach))
        {
            _ready.Tell(ent, "wg-dwarf-forge-far");
            return false;
        }

        if (!HoldsHammer(ent))
        {
            _ready.Tell(ent, "wg-dwarf-forge-hammer");
            return false;
        }

        if (!TryFindMetal(ent, good, out var metal) || !_stack.Use(metal.Value, good.Amount))
        {
            _popup.PopupEntity(Loc.GetString("wg-dwarf-forge-metal", ("amount", good.Amount), ("metal", Loc.GetString(good.MetalName))),
                ent, ent);
            return false;
        }

        var piece = SpawnAtPosition(ent.Comp.PiecePrototype, Transform(forge).Coordinates);
        var comp = EnsureComp<WGForgePieceComponent>(piece);
        comp.Smith = ent;
        comp.Forge = forge;
        comp.Good = good.ID;
        forge.Comp.Piece = piece;
        ent.Comp.Piece = piece;
        Heat((piece, comp), ent.Comp);
        _ready.Tell(ent, "wg-dwarf-forge-start");
        return true;
    }

    private bool IsHot(EntityUid? piece)
    {
        return piece is { } uid && !TerminatingOrDeleted(uid);
    }

    private bool HoldsHammer(EntityUid smith)
    {
        return _hands.EnumerateHeld(smith).Any(held => _tools.HasQuality(held, Hammering));
    }

    private bool TryFindMetal(EntityUid smith, WGForgeGoodPrototype good, [NotNullWhen(true)] out EntityUid? metal)
    {
        foreach (var held in _hands.EnumerateHeld(smith))
        {
            if (!TryComp<StackComponent>(held, out var stack) || stack.StackTypeId != good.Metal.Id || stack.Count < good.Amount)
                continue;

            metal = held;
            return true;
        }

        metal = null;
        return false;
    }

    /// <summary>Sets the metal's next glow.</summary>
    private void Heat(Entity<WGForgePieceComponent> piece, WGSmithComponent smith)
    {
        piece.Comp.PeakAt = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(smith.MinGap, smith.MaxGap));
        piece.Comp.Struck = false;
        Dirty(piece);
    }

    private void OnInteractUsing(Entity<WGForgeComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Piece is not { } hot || TerminatingOrDeleted(hot) || !_tools.HasQuality(args.Used, Hammering)
            || !TryComp<WGForgePieceComponent>(hot, out var piece))
            return;

        args.Handled = true;
        if (piece.Smith != args.User)
        {
            _popup.PopupEntity(Loc.GetString("wg-dwarf-forge-not-yours"), ent, args.User);
            return;
        }

        Strike((hot, piece));
    }

    /// <summary>Judges a blow. Only the first since the metal last cooled counts, so hammering away at it doesn't help.</summary>
    public void Strike(Entity<WGForgePieceComponent> piece)
    {
        if (piece.Comp.Struck || !TryComp<WGSmithComponent>(piece.Comp.Smith, out var smith) || !_ready.CanAct(piece.Comp.Smith))
            return;

        piece.Comp.Struck = true;
        Dirty(piece);
        var good = Math.Abs((_timing.CurTime - piece.Comp.PeakAt).TotalSeconds) <= smith.Window;
        if (good)
            piece.Comp.Hits++;

        _audio.PlayPvs(good ? HitSound : MissSound, piece, AudioParams.Default.WithVariation(0.05f).WithVolume(-4f));
        _popup.PopupEntity(Loc.GetString(good ? "wg-dwarf-forge-hit" : "wg-dwarf-forge-miss"), piece, piece.Comp.Smith);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var pieces = EntityQueryEnumerator<WGForgePieceComponent>();
        while (pieces.MoveNext(out var uid, out var piece))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (!TryComp<WGSmithComponent>(piece.Smith, out var smith)
                || TerminatingOrDeleted(piece.Forge)
                || !_ready.CanAct(piece.Smith)
                || !HoldsHammer(piece.Smith)
                || !_transform.InRange(piece.Smith, uid, smith.Reach))
            {
                Finish((uid, piece), smith, false);
                continue;
            }

            if (_timing.CurTime <= piece.PeakAt + TimeSpan.FromSeconds(smith.Window))
                continue;

            piece.Blows++;
            if (piece.Blows >= smith.Blows)
                Finish((uid, piece), smith, piece.Hits >= smith.PlainHits);
            else
                Heat((uid, piece), smith);
        }
    }

    /// <summary>Takes the metal off the forge, as a finished piece or as half of what went in.</summary>
    private void Finish(Entity<WGForgePieceComponent> piece, WGSmithComponent? smith, bool made)
    {
        var smithUid = piece.Comp.Smith;
        var coords = Transform(piece).Coordinates;
        if (smith != null)
            smith.Piece = null;
        if (TryComp<WGForgeComponent>(piece.Comp.Forge, out var forge))
            forge.Piece = null;
        QueueDel(piece);

        if (piece.Comp.Good is not { } id || !_proto.TryIndex(id, out var good))
            return;

        if (!made || smith == null)
        {
            if (good.Amount / 2 > 0)
                _stack.SpawnMultiple(_proto.Index(good.Metal).Spawn, good.Amount / 2, coords);
            if (!TerminatingOrDeleted(smithUid))
                _ready.Tell(smithUid, "wg-dwarf-forge-botched");
            return;
        }

        var result = SpawnAtPosition(good.Result, coords);
        var fine = piece.Comp.Hits >= smith.FineHits;
        EnsureComp<WGForgedGoodComponent>(result).Fine = fine;
        if (TryComp<WGMakerComponent>(smithUid, out var maker))
            _marks.Note((smithUid, maker), result);
        _hands.PickupOrDrop(smithUid, result);
        _ready.Tell(smithUid, fine ? "wg-dwarf-forge-fine" : "wg-dwarf-forge-plain");
    }

    private void OnExamined(Entity<WGForgedGoodComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString(ent.Comp.Fine ? "wg-dwarf-forge-examine-fine" : "wg-dwarf-forge-examine-plain"));
    }
}
