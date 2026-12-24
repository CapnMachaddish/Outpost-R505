using System.Numerics;
using Content.Shared._WG.RaceDwarf;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Localizations;
using Content.Shared.Mining.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceDwarf;

/// <summary>
/// The Sound the rock verb. After a knock, one line about the nearest vein beyond the dwarf's sight: which way, roughly how
/// far and what it rings like. It looks at veins in natural rock and nothing else, so an empty answer means only that.
/// </summary>
public sealed partial class WGStoneEarSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGDwarfOreSystem _ore = default!;
    [Dependency] private WGDwarfReadySystem _ready = default!;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/ear-listen.svg.192dpi.png"));

    /// <summary>Up to how far each word for a distance goes, in tiles.</summary>
    private static readonly (float Reach, LocId Word)[] Distances =
    {
        (8f, "wg-dwarf-knock-near"),
        (11f, "wg-dwarf-knock-off"),
        (float.MaxValue, "wg-dwarf-knock-far"),
    };

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStoneEarComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGStoneEarComponent, WGKnockDoAfterEvent>(OnKnocked);
        SubscribeLocalEvent<WGStoneEarComponent, RejuvenateEvent>(OnRejuvenate);
    }

    private void OnRejuvenate(Entity<WGStoneEarComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.NextKnock = TimeSpan.Zero;
    }

    private void OnGetVerbs(Entity<WGStoneEarComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !_ore.IsNaturalRock(args.Target))
            return;

        var rock = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryKnock(ent, rock),
            Text = Loc.GetString("wg-dwarf-knock-verb"),
            Message = Loc.GetString("wg-dwarf-knock-verb-message"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Starts a knock, or says why not.</summary>
    public bool TryKnock(Entity<WGStoneEarComponent> ent, EntityUid rock)
    {
        if (TerminatingOrDeleted(rock) || !_ore.IsNaturalRock(rock) || _ready.Refuses(ent))
            return false;

        if (_timing.CurTime < ent.Comp.NextKnock)
        {
            _ready.Tell(ent, "wg-dwarf-knock-wait");
            return false;
        }

        if (_hands.GetActiveItem(ent.Owner) is { } held && !_tags.HasTag(held, ent.Comp.KnockTag))
        {
            _ready.Tell(ent, "wg-dwarf-knock-hand");
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, new WGKnockDoAfterEvent(), ent, rock)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            // One knock at a time, whichever rock it is on.
            DuplicateCondition = DuplicateConditions.SameEvent,
            CancelDuplicate = false,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        ent.Comp.NextKnock = _timing.CurTime + ent.Comp.StartCooldown;
        Knock(ent, rock);
        return true;
    }

    private void OnKnocked(Entity<WGStoneEarComponent> ent, ref WGKnockDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } rock)
            return;

        args.Handled = true;
        ent.Comp.NextKnock = _timing.CurTime + ent.Comp.Cooldown;
        Knock(ent, rock);
        _popup.PopupEntity(Listen(ent), rock, ent, PopupType.Medium);
    }

    private void Knock(Entity<WGStoneEarComponent> ent, EntityUid rock)
    {
        _audio.PlayPvs(ent.Comp.KnockSound, rock, AudioParams.Default.WithMaxDistance(ent.Comp.KnockHeard));
    }

    /// <summary>What the rock tells the dwarf.</summary>
    public string Listen(Entity<WGStoneEarComponent> ent)
    {
        if (FindVein(ent) is not { } found)
            return Loc.GetString("wg-dwarf-knock-nothing");

        var word = Distances[^1].Word;
        foreach (var (reach, name) in Distances)
        {
            if (found.Offset.Length() > reach)
                continue;

            word = name;
            break;
        }

        return Loc.GetString("wg-dwarf-knock-found",
            ("sound", Loc.GetString(found.Ring.Sound)),
            ("distance", Loc.GetString(word)),
            ("direction", ContentLocalizationManager.FormatDirection(OnScreen(ent, found.Offset).GetDir()).ToLowerInvariant()));
    }

    /// <summary>The nearest vein out of sight and within hearing: how far it is from the dwarf, and what it rings like.</summary>
    public (Vector2 Offset, WGOreRingPrototype Ring)? FindVein(Entity<WGStoneEarComponent> ent)
    {
        var here = _transform.GetMapCoordinates(ent);
        var nearest = ent.Comp.Range;
        var sight = ent.Comp.SightRange;
        if (TryComp<MiningScannerViewerComponent>(ent, out var viewer))
            sight = MathF.Max(sight, viewer.ViewRange);

        (Vector2, WGOreRingPrototype)? found = null;
        foreach (var vein in _lookup.GetEntitiesInRange<OreVeinComponent>(here, ent.Comp.Range))
        {
            var offset = _transform.GetWorldPosition(vein) - here.Position;
            var distance = offset.Length();
            if (distance <= sight || distance > nearest || !_ore.IsNaturalRock(vein) || !_ore.TryGetVein(vein, out _, out _, out var ring))
                continue;

            nearest = distance;
            found = (offset, ring);
        }

        return found;
    }

    /// <summary>An offset in the world as the dwarf's player sees it, up being north.</summary>
    private Vector2 OnScreen(EntityUid uid, Vector2 offset)
    {
        return TryComp<InputMoverComponent>(uid, out var mover)
            ? (-_mover.GetParentGridAngle(mover)).RotateVec(offset)
            : offset;
    }
}
