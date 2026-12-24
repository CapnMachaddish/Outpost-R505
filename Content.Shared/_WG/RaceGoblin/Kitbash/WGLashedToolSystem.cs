using System.Linq;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Prying.Components;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Shared._WG.RaceGoblin.Kitbash;

/// <summary>
/// Makes a lashed tool do the job of the end that points outward. What it can do is read off that tool every time, on the
/// server and the client alike.
/// </summary>
public sealed partial class WGLashedToolSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tools = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLashedToolComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGLashedToolComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGLashedToolComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGLashedToolComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<WGLashedToolComponent, ExaminedEvent>(OnExamined);
    }

    private void OnStartup(Entity<WGLashedToolComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnState(Entity<WGLashedToolComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Refresh(ent);
    }

    private void OnInserted(Entity<WGLashedToolComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        Refresh(ent);
    }

    private void OnUseInHand(Entity<WGLashedToolComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || Pointing(ent) == null)
            return;

        args.Handled = true;
        if (InUse(ent, args.User))
        {
            _popup.PopupClient(Loc.GetString("wg-lashed-in-use"), ent, args.User);
            return;
        }

        Turn(ent, args.User);
    }

    /// <summary>Whether its user is in the middle of a job with it. The end that started a job has to finish it.</summary>
    private bool InUse(EntityUid tool, EntityUid user)
    {
        return TryComp<DoAfterComponent>(user, out var doing)
               && doing.DoAfters.Values.Any(job => job.Args.Used == tool && !job.Cancelled && !job.Completed);
    }

    /// <summary>The tool that does the work now, or with <paramref name="other"/> the one at the back.</summary>
    public EntityUid? Pointing(Entity<WGLashedToolComponent> ent, bool other = false)
    {
        var slot = ent.Comp.Turned != other ? WGLashedToolComponent.SecondSlot : WGLashedToolComponent.FirstSlot;
        return Inside(ent, slot);
    }

    /// <summary>What ties the two together.</summary>
    public EntityUid? Binding(Entity<WGLashedToolComponent> ent)
    {
        return Inside(ent, WGLashedToolComponent.BindingContainer);
    }

    private EntityUid? Inside(EntityUid uid, string container)
    {
        return _containers.TryGetContainer(uid, container, out var found) && found.ContainedEntities.Count > 0
            ? found.ContainedEntities[0]
            : null;
    }

    /// <summary>Turns it round, so that the other tool points outward. That tool is heard as it comes up.</summary>
    public void Turn(Entity<WGLashedToolComponent> ent, EntityUid? user = null)
    {
        ent.Comp.Turned = !ent.Comp.Turned;
        Dirty(ent);
        Refresh(ent);

        if (Pointing(ent) is not { } half)
            return;

        _audio.PlayPredicted(CompOrNull<ToolComponent>(half)?.UseSound, ent, user);
        if (user != null)
            _popup.PopupClient(Loc.GetString("wg-lashed-turned", ("half", half)), ent, user);
    }

    /// <summary>Has it do what the tool that points outward does, no faster and by the same rules.</summary>
    public void Refresh(Entity<WGLashedToolComponent> ent)
    {
        if (Pointing(ent) is not { } half)
            return;

        _tools.WgActAs(ent, half, ent.Comp.Speed);
        if (TryComp<PryingComponent>(ent, out var prying))
        {
            prying.Enabled = false;
            if (TryComp<PryingComponent>(half, out var from))
            {
                prying.Enabled = from.Enabled;
                prying.SpeedModifier = from.SpeedModifier * ent.Comp.Speed;
                prying.InstaPry = from.InstaPry;
                prying.UseSound = from.UseSound;
            }

            if (_net.IsServer)
                Dirty(ent.Owner, prying);
        }

        var ev = new WGLashedToolChangedEvent();
        RaiseLocalEvent(ent, ref ev);
    }

    /// <summary>Both tools are named to anyone who looks closely.</summary>
    private void OnExamined(Entity<WGLashedToolComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || Pointing(ent) is not { } half || Pointing(ent, true) is not { } other)
            return;

        args.PushMarkup(Binding(ent) is { } binding
            ? Loc.GetString("wg-lashed-examine-bound", ("half", half), ("other", other), ("binding", binding))
            : Loc.GetString("wg-lashed-examine", ("half", half), ("other", other)));
        PushPieces(half, args);
        PushPieces(other, args);
        args.PushMarkup(Loc.GetString("wg-lashed-examine-turn", ("half", half)));
    }

    /// <summary>Names the rubbish in a rigged tool that is tied to another, where nobody can look at it alone.</summary>
    private void PushPieces(EntityUid tool, ExaminedEvent args)
    {
        if (_containers.TryGetContainer(tool, WGLashedToolComponent.RiggedScraps, out var scraps) && scraps.ContainedEntities.Count > 0)
        {
            args.PushMarkup(Loc.GetString("wg-lashed-examine-pieces", ("tool", tool),
                ("pieces", string.Join(", ", scraps.ContainedEntities.Select(piece => Name(piece))))));
        }
    }
}
