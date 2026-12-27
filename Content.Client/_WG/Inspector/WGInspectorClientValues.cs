using System.Linq;
using System.Text;
using Content.Shared._WG.Inspector;

namespace Content.Client._WG.Inspector;

/// <summary>
/// Reads the client's own values of an entity through the engine's View Variables manager, since the client may not look
/// into types itself. It only reads.
/// </summary>
public sealed class WGInspectorClientValues
{
    private readonly IEntityManager _entities;
    private readonly IViewVariablesManager _vvm;
    private readonly WGInspectorFormat _format;

    public WGInspectorClientValues(IEntityManager entities, IViewVariablesManager vvm, WGInspectorFormat format)
    {
        _entities = entities;
        _vvm = vvm;
        _format = format;
    }

    /// <summary>The components the client has on an entity; none if it doesn't have the entity.</summary>
    public HashSet<string> Components(NetEntity entity)
    {
        var names = new HashSet<string>();
        if (!_entities.TryGetEntity(entity, out var uid) || !_entities.EntityExists(uid.Value))
            return names;

        foreach (var component in _entities.GetComponents(uid.Value))
        {
            names.Add(_entities.ComponentFactory.GetComponentName(component.GetType()));
        }

        return names;
    }

    /// <summary>The fields the client shows of a component, for one the server doesn't have.</summary>
    public List<string> Fields(NetEntity entity, string component)
    {
        if (!_entities.TryGetEntity(entity, out var uid))
            return new List<string>();

        try
        {
            var path = $"/entity/{uid.Value}/{component}";
            return _vvm.ListPath(path, new VVListPathOptions { ListIndexers = false })
                .Select(full => full.Substring(full.LastIndexOf('/') + 1))
                .Where(name => name.Length > 0 && !name.Contains('{') && !name.Contains('['))
                .Distinct()
                .OrderBy(name => name)
                .ToList();
        }
        catch (Exception)
        {
            // A getter that fails stops the engine's listing.
            return new List<string>();
        }
    }

    /// <summary>The client's value at a path, or null if it has none there or can't reach it.</summary>
    public WGInspectorValue? Read(NetEntity entity, WGInspectorPath path)
    {
        if (!_entities.TryGetEntity(entity, out var uid) || !_entities.EntityExists(uid.Value))
            return null;

        var full = new StringBuilder();
        full.Append("/entity/");
        full.Append(uid.Value.ToString());
        full.Append('/');
        full.Append(path.Component);
        foreach (var step in path.Steps)
        {
            if (step.Length > 1 && step[0] == '#')
            {
                full.Append('[');
                full.Append(step.Substring(1));
                full.Append(']');
                continue;
            }

            // Keys of dictionaries and entries of sets have no path of their own here.
            if (step.Length == 0 || step[0] is '@' or '=')
                return null;

            full.Append('/');
            full.Append(step);
        }

        try
        {
            if (_vvm.ResolvePath(full.ToString()) is not { } resolved)
                return null;

            return _format.Format(resolved.Get());
        }
        catch (Exception)
        {
            return null;
        }
    }
}
