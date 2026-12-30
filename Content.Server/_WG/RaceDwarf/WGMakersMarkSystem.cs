using System.Linq;
using Content.Server._WG.Remade.Gifts;
using Content.Server.Construction.Components;
using Content.Server.Lathe.Components;
using Content.Shared._Goobstation.Construction;
using Content.Shared._WG.RaceDwarf;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Construction.Steps;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Lathe;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.NameModifier.Components;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tools.Components;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceDwarf;

/// <summary>
/// The maker's mark. What a <see cref="WGMakerComponent"/> body builds, prints or forges is remembered on the body, not on the
/// thing, so nothing in the game is tagged until somebody strikes a mark.
/// </summary>
public sealed partial class WGMakersMarkSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGDwarfReadySystem _ready = default!;

    /// <summary>The materials and stacks that count as metal.</summary>
    private static readonly HashSet<string> Metals = new()
    {
        "Steel", "MetalRod", "Plasteel", "Plastitanium", "Gold", "Silver", "Brass", "Copper", "Uranium", "Bananium",
    };

    /// <summary>How long an unfinished build is remembered, and how many things at most.</summary>
    private static readonly TimeSpan Forget = TimeSpan.FromMinutes(30);
    private const int MostMade = 60;

    private static readonly SoundSpecifier StrikeSound = new SoundPathSpecifier("/Audio/Items/welder2.ogg");
    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/file-signature.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMakerComponent, ConstructedEvent>(OnConstructed);
        SubscribeLocalEvent<WGMakerComponent, WGBuildAdvancedEvent>(OnBuildAdvanced);
        SubscribeLocalEvent<WGMakerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGMakerComponent, WGStrikeMarkDoAfterEvent>(OnStruck);
        SubscribeLocalEvent<LatheComponent, WGLatheProducedEvent>(OnPrinted);
        SubscribeLocalEvent<WGMakersMarkComponent, ExaminedEvent>(OnExamined);
    }

    private void OnConstructed(Entity<WGMakerComponent> ent, ref ConstructedEvent args)
    {
        if (IsMetalwork(args.Entity))
            Note(ent, args.Entity);
    }

    /// <summary>A building step on this body's own work makes the next stage its own too. One on anybody else's doesn't.</summary>
    private void OnBuildAdvanced(Entity<WGMakerComponent> ent, ref WGBuildAdvancedEvent args)
    {
        if (ent.Comp.Made.Remove(args.Old))
            Note(ent, args.New);
    }

    private void OnPrinted(Entity<LatheComponent> ent, ref WGLatheProducedEvent args)
    {
        if (ent.Comp.PrintingShared
            || !TryComp<LatheProducingComponent>(ent, out var producing)
            || producing.Actor is not { } actor
            || !TryComp<WGMakerComponent>(actor, out var maker)
            || ent.Comp.CurrentRecipe is not { } recipe
            || !recipe.Materials.Keys.Any(material => Metals.Contains(material.Id)))
            return;

        Note((actor, maker), args.Product);
    }

    private bool IsMetalwork(EntityUid built)
    {
        return TryComp<ConstructionComponent>(built, out var construction)
               && _proto.TryIndex<ConstructionGraphPrototype>(construction.Graph, out var graph)
               && graph.Nodes.Values
                   .SelectMany(node => node.Edges)
                   .SelectMany(edge => edge.Steps)
                   .Any(step => step is MaterialConstructionGraphStep material && Metals.Contains(material.MaterialPrototypeId));
    }

    /// <summary>Remembers that this body made something of metal just now.</summary>
    public void Note(Entity<WGMakerComponent> ent, EntityUid made)
    {
        // A stack merges and splits, so no mark would hold on it.
        if (HasComp<StackComponent>(made) || HasComp<MobStateComponent>(made))
            return;

        var now = _timing.CurTime;
        foreach (var (uid, at) in ent.Comp.Made.ToArray())
        {
            if (TerminatingOrDeleted(uid) || now - at > Forget)
                ent.Comp.Made.Remove(uid);
        }

        if (ent.Comp.Made.Count >= MostMade)
            ent.Comp.Made.Remove(ent.Comp.Made.MinBy(pair => pair.Value).Key);

        ent.Comp.Made[made] = now;
    }

    /// <summary>Whether this body made the thing lately enough to mark it, and nobody has yet.</summary>
    public bool CanMark(Entity<WGMakerComponent> ent, EntityUid target)
    {
        return ent.Comp.Made.TryGetValue(target, out var at)
               && _timing.CurTime - at <= ent.Comp.Window
               && !HasComp<WGMakersMarkComponent>(target);
    }

    private void OnGetVerbs(Entity<WGMakerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Using is not { } welder || !HasComp<WelderComponent>(welder)
            || !CanMark(ent, args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryStrike(ent, target, welder),
            Text = Loc.GetString("wg-dwarf-mark-verb"),
            Message = Loc.GetString("wg-dwarf-mark-verb-message", ("name", RealName(ent))),
            Icon = VerbIcon,
        });
    }

    /// <summary>Starts striking the mark, or says why not.</summary>
    public bool TryStrike(Entity<WGMakerComponent> ent, EntityUid target, EntityUid welder)
    {
        if (TerminatingOrDeleted(target) || !CanMark(ent, target) || _ready.Refuses(ent) || !CanSign(ent, welder))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, new WGStrikeMarkDoAfterEvent(), ent, target, welder)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    /// <summary>
    /// The character's real name: the one their mind was given, since a scrambled body keeps its new name for good. A body
    /// without a mind has only its own.
    /// </summary>
    private string RealName(EntityUid maker)
    {
        return _mind.TryGetMind(maker, out _, out var mind) && !string.IsNullOrWhiteSpace(mind.CharacterName)
            ? mind.CharacterName
            : BodyName(maker);
    }

    /// <summary>The body's name without anything put around it for a while.</summary>
    private string BodyName(EntityUid maker)
    {
        return TryComp<NameModifierComponent>(maker, out var modifier) ? modifier.BaseName : Name(maker);
    }

    /// <summary>
    /// The mark is the maker's real name, so it can't be struck while those around would read another one, on a mask, an ID or
    /// a scrambled body.
    /// </summary>
    private bool CanSign(EntityUid maker, EntityUid welder)
    {
        if (!HasComp<WelderComponent>(welder) || !_toggle.IsActivated(welder))
        {
            _ready.Tell(maker, "wg-dwarf-mark-unlit");
            return false;
        }

        if (Identity.Name(maker, EntityManager) == Name(maker) && BodyName(maker) == RealName(maker))
            return true;

        _ready.Tell(maker, "wg-dwarf-mark-hidden");
        return false;
    }

    private void OnStruck(Entity<WGMakerComponent> ent, ref WGStrikeMarkDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || args.Used is not { } welder
            || HasComp<WGMakersMarkComponent>(target) || !ent.Comp.Made.TryGetValue(target, out var at) || !CanSign(ent, welder))
            return;

        args.Handled = true;
        var mark = AddComp<WGMakersMarkComponent>(target);
        mark.Maker = RealName(ent);
        mark.MadeAt = (DateTimeOffset.UtcNow - (_timing.CurTime - at)).ToUnixTimeSeconds();
        _audio.PlayPvs(StrikeSound, target);
        _popup.PopupEntity(Loc.GetString("wg-dwarf-mark-done"), target, ent);
    }

    private void OnExamined(Entity<WGMakersMarkComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("wg-dwarf-mark-examine", ("name", FormattedMessage.EscapeText(ent.Comp.Maker))));
        if (HasComp<WGMakerComponent>(args.Examiner))
            args.PushMarkup(Age(DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(ent.Comp.MadeAt)));
    }

    /// <summary>How old the work is, in words.</summary>
    private string Age(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1))
            return Loc.GetString("wg-dwarf-mark-age-new");
        if (age < TimeSpan.FromHours(1))
            return Loc.GetString("wg-dwarf-mark-age-minutes", ("count", (int) age.TotalMinutes));
        return age < TimeSpan.FromDays(2)
            ? Loc.GetString("wg-dwarf-mark-age-hours", ("count", (int) age.TotalHours))
            : Loc.GetString("wg-dwarf-mark-age-days", ("count", (int) age.TotalDays));
    }
}
