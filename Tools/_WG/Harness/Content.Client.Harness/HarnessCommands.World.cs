using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client.Actions;
using Content.Client.Gameplay;
using Content.Client.Harness.Protocol;
using Content.Client.UserInterface.Systems.Actions;
using Content.Client.Viewport;
using Content.Shared.Actions;
using Content.Shared.Input;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.Client.Harness;

// The game world: finding entities, clicking on them and using actions.
public sealed partial class HarnessCommands
{
    private const int MaxListed = 60;

    private IEnumerator<object?> World(CommandLine line)
    {
        var what = line.Need("list, click, point or drag");
        return what switch
        {
            "list" => WorldList(line),
            "click" => WorldClick(line),
            "point" => WorldPoint(line),
            "drag" => WorldDrag(line),
            _ => throw new HarnessException($"'{what}' is not list, click, point or drag"),
        };
    }

    private object DescribeEntity(EntityUid uid)
    {
        var meta = _entities.GetComponent<MetaDataComponent>(uid);
        var xform = _entities.GetComponent<TransformComponent>(uid);
        var map = _entities.System<TransformSystem>().GetMapCoordinates(uid, xform);
        return new
        {
            // The server's number, so it fits console commands that take an entity.
            id = _entities.GetNetEntity(uid).Id,
            name = meta.EntityName,
            proto = meta.EntityPrototype?.ID,
            map = (int) map.MapId,
            pos = Round(map.Position),
            grid = xform.GridUid is { } grid ? (int?) _entities.GetNetEntity(grid).Id : null,
            local = Round(xform.LocalPosition),
        };
    }

    private static double[] Round(Vector2 v) => [Math.Round(v.X, 2), Math.Round(v.Y, 2)];

    private MapCoordinates PlayerPosition()
    {
        if (_player.LocalEntity is not { } user || !_entities.EntityExists(user))
            throw new HarnessException("you have no body in the game");

        return _entities.System<TransformSystem>().GetMapCoordinates(user);
    }

    /// <summary>
    /// The entities a word fits, nearest first: a server number, "me", a prototype, or a part of a name. Only what lies
    /// in the open, unless asked for what is inside others too: organs, pockets and actions hide what is looked for.
    /// </summary>
    private List<EntityUid> FindEntities(string word, float radius, bool inside = false)
    {
        word = CommandLine.Unquote(word);
        if (word is "me" or "self")
            return _player.LocalEntity is { } self ? [self] : [];

        if (int.TryParse(word, out var id))
            return _entities.TryGetEntity(new NetEntity(id), out var known) ? [known.Value] : [];

        var center = PlayerPosition();
        var transforms = _entities.System<TransformSystem>();
        var near = new List<(EntityUid Uid, float Distance, bool Exact)>();
        var query = _entities.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.MapID != center.MapId || !inside && (meta.Flags & MetaDataFlags.InContainer) != 0)
                continue;

            var exact = meta.EntityPrototype?.ID == word || string.Equals(meta.EntityName, word, StringComparison.OrdinalIgnoreCase);
            if (word.Length > 0 && !exact && !meta.EntityName.Contains(word, StringComparison.OrdinalIgnoreCase)
                && meta.EntityPrototype?.ID.Contains(word, StringComparison.OrdinalIgnoreCase) != true)
                continue;

            var distance = (transforms.GetWorldPosition(xform) - center.Position).Length();
            if (distance <= radius)
                near.Add((uid, distance, exact));
        }

        return near.OrderByDescending(n => n.Exact).ThenBy(n => n.Distance).Select(n => n.Uid).ToList();
    }

    private bool TryFindEntity(string word, out EntityUid uid)
    {
        uid = default;
        if (_player.LocalEntity == null)
            return false;

        var found = FindEntities(word, 30);
        if (found.Count == 0)
            return false;

        uid = found[0];
        return true;
    }

    private IEnumerator<object?> WorldList(CommandLine line)
    {
        var radius = line.Option("radius") is { } text ? CommandLine.ParseNumber(text, "--radius") : 10;
        var inside = line.Flag("inside");
        var found = FindEntities(line.Rest, radius, inside);
        yield return new { count = found.Count, entities = found.Take(MaxListed).Select(DescribeEntity).ToArray() };
    }

    // An entity, "x,y" on the map, or "+x,y" from the player.
    private MapCoordinates Target(string word)
    {
        var relative = word.StartsWith('+');
        if (CommandLine.TryParsePair(relative ? word[1..] : word, out var x, out var y))
        {
            var me = PlayerPosition();
            return new MapCoordinates(relative ? me.Position + new Vector2(x, y) : new Vector2(x, y), me.MapId);
        }

        return TryFindEntity(word, out var uid)
            ? _entities.System<TransformSystem>().GetMapCoordinates(uid)
            : throw new HarnessException($"no entity '{word}' within 30 tiles");
    }

    private Vector2 PointInWorld(MapCoordinates target)
    {
        if (_states.CurrentState is not IMainViewportState state)
            throw new HarnessException("there is no game view here");

        var viewport = state.Viewport.Viewport;
        if (viewport.Eye?.Position.MapId != target.MapId)
            throw new HarnessException("that is on another map");

        var point = viewport.WorldToScreen(target.Position);
        if (!viewport.GlobalPixelRect.Contains((Vector2i) point))
            throw new HarnessException("that is outside the game view; move closer");

        if (_input.ControlAt(point) is not { } hit || hit is not ScalingViewport)
            throw new HarnessException($"{_input.ControlAt(point)?.GetType().Name ?? "nothing"} covers that part of the game view");

        return point;
    }

    private IEnumerator<object?> WorldClick(CommandLine line)
    {
        // The last word is how to click when it is one of these; the rest is the target.
        var words = line.NeedRest("an entity or x,y").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var function = words.Count > 1 ? words[^1] switch
        {
            "use" => EngineKeyFunctions.Use,
            "alt" => ContentKeyFunctions.AltActivateItemInWorld,
            "activate" => ContentKeyFunctions.ActivateItemInWorld,
            "examine" => ContentKeyFunctions.ExamineEntity,
            "rclick" => EngineKeyFunctions.UseSecondary,
            _ => default(BoundKeyFunction?),
        } : null;
        if (function != null)
            words.RemoveAt(words.Count - 1);

        foreach (var step in MoveInWorld(string.Join(' ', words)))
        {
            yield return step;
        }

        var hit = _states.CurrentState is GameplayStateBase game && _states.CurrentState is IMainViewportState view
            ? game.GetClickedEntity(view.Viewport.Viewport.PixelToMap(_input.Pointer), view.Viewport.Viewport.Eye)
            : null;
        foreach (var step in Tap(function ?? EngineKeyFunctions.Use, Hold))
        {
            yield return step;
        }

        // What the click landed on, which may be something lying on top of what was asked for.
        yield return new { hit = hit is { } uid && _entities.EntityExists(uid) ? DescribeEntity(uid) : null, at = Round(_input.Pointer) };
    }

    private IEnumerable<object?> MoveInWorld(string target)
    {
        _input.Move(PointInWorld(Target(target)));
        return Frames(3);
    }

    private IEnumerator<object?> WorldPoint(CommandLine line)
    {
        foreach (var step in MoveInWorld(line.NeedRest("an entity or x,y")))
        {
            yield return step;
        }

        yield return new { at = Round(_input.Pointer) };
    }

    private IEnumerator<object?> WorldDrag(CommandLine line)
    {
        var from = line.Need("an entity or x,y");
        var to = line.Need("an entity or x,y to drag it to");
        foreach (var step in MoveInWorld(from))
        {
            yield return step;
        }

        var start = _input.Pointer;
        var end = PointInWorld(Target(to));
        _pressed = _input.KeysFor(EngineKeyFunctions.Use);
        _input.KeysDown(_pressed);
        foreach (var step in Pause(Hold))
        {
            yield return step;
        }

        const int Moves = 15;
        for (var i = 1; i <= Moves; i++)
        {
            _input.Move(Vector2.Lerp(start, end, i / (float) Moves));
            yield return null;
        }

        foreach (var step in Pause(Hold))
        {
            yield return step;
        }

        Release();
        foreach (var step in Frames(3))
        {
            yield return step;
        }

        yield return "dragged";
    }

    private IEnumerator<object?> Action(CommandLine line)
    {
        var system = _entities.System<ActionsSystem>();
        var actions = system.GetClientActions()
            .Select(a => (a.Id, a.Comp, Meta: _entities.GetComponent<MetaDataComponent>(a.Id))).ToList();
        if (line.Next() is not { } word)
        {
            yield return actions.Select(a => new
            {
                proto = a.Meta.EntityPrototype?.ID,
                name = a.Meta.EntityName,
                enabled = a.Comp.Enabled,
                toggled = a.Comp.Toggled,
                target = a.Comp is BaseTargetActionComponent,
                cooldown = a.Comp.Cooldown is { } c && c.End > _timing.CurTime ? Math.Round((c.End - _timing.CurTime).TotalSeconds, 1) : 0,
            }).ToArray();
            yield break;
        }

        word = CommandLine.Unquote(word);
        var action = actions.FirstOrDefault(a => a.Meta.EntityPrototype?.ID == word || a.Meta.EntityName == word);
        if (action.Comp == null)
            throw new HarnessException($"you have no action '{word}'; there are {string.Join(", ", actions.Select(a => a.Meta.EntityPrototype?.ID))}");

        if (!action.Comp.Enabled)
            throw new HarnessException($"{word} is disabled");

        if (action.Comp is BaseTargetActionComponent)
        {
            var target = line.NeedRest("a target: this action needs an entity or x,y");
            var controller = _uiManager.GetUIController<ActionUIController>();
            var start = typeof(ActionUIController).GetMethod("StartTargeting", BindingFlags.Instance | BindingFlags.NonPublic)
                        ?? throw new MissingMethodException("ActionUIController has no StartTargeting any more: update the harness.");
            start.Invoke(controller, [action.Id, action.Comp]);
            foreach (var step in MoveInWorld(target))
            {
                yield return step;
            }

            foreach (var step in Tap(EngineKeyFunctions.Use, Hold))
            {
                yield return step;
            }
        }
        else
        {
            system.TriggerAction(action.Id, action.Comp);
        }

        foreach (var step in Pause(TimeSpan.FromSeconds(0.3)))
        {
            yield return step;
        }

        yield return $"used {word}";
    }
}
