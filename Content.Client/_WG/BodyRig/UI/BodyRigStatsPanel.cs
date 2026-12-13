using System.Linq;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.BodyRig.UI;

/// <summary>Lists what a custom body comes to in play, next to a human's: what is better in green, what is worse in red.</summary>
public sealed partial class BodyRigStatsPanel : BoxContainer
{
    [Dependency] private IEntityManager _entMan = default!;

    /// <summary>Whether only what differs from a human is listed.</summary>
    private readonly bool _differences;

    private readonly List<BodyRigStat> _stats = new();

    private BodyRigSystem? _bodies;

    /// <summary>The saved body shown, and the species that wears it.</summary>
    private (string Hash, string Species)? _wanted;

    private (string Hash, string Species)? _shown;

    /// <summary>What is listed, for the tests.</summary>
    public IReadOnlyList<BodyRigStat> Stats => _stats;

    public BodyRigStatsPanel(bool differences)
    {
        IoCManager.InjectDependencies(this);
        _differences = differences;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 2;
        HorizontalExpand = true;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (!_entMan.TrySystem(out _bodies))
            return;

        _bodies.BodyLoaded += OnBody;
        _bodies.BodyMissing += OnBody;
        Fetch();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_bodies == null)
            return;

        _bodies.BodyLoaded -= OnBody;
        _bodies.BodyMissing -= OnBody;
        _bodies = null;
    }

    private void OnBody(string hash)
    {
        if (_wanted?.Hash != hash)
            return;

        _shown = null;
        Fetch();
    }

    /// <summary>Shows a saved body, once it is here. Null shows nothing.</summary>
    public void Show(string? hash, string species)
    {
        _wanted = hash != null ? (hash, species) : null;
        if (_wanted == null)
        {
            _shown = null;
            Clear(null);
        }

        Fetch();
    }

    private void Fetch()
    {
        if (_bodies == null || _wanted is not { } wanted || _shown == wanted)
            return;

        if (!_bodies.TryGetBody(wanted.Hash, out var rig))
        {
            Clear(_bodies.IsMissing(wanted.Hash) ? "wg-body-rig-stats-missing" : "wg-body-rig-stats-loading");
            return;
        }

        _shown = wanted;
        Show(rig, BodyRigSize.Silhouette(rig), wanted.Species);
    }

    /// <summary>Shows a body, or that there is none.</summary>
    /// <param name="silhouette">What it shows (<see cref="BodyRigSize.Silhouette"/>).</param>
    public void Show(BodyRigData? rig, int silhouette, string? species)
    {
        if (rig == null)
        {
            Clear("wg-body-rig-stats-species");
            return;
        }

        var stats = _entMan.System<BodyRigShapeSystem>().Stats(rig, silhouette, species);
        if (_differences)
            stats.RemoveAll(stat => stat.Tone == BodyRigStatTone.Same);

        if (stats.Count == 0)
        {
            Clear("wg-body-rig-stats-none");
            return;
        }

        if (stats.SequenceEqual(_stats))
            return;

        Clear(null);
        _stats.AddRange(stats);
        BodyRigStatGroup? group = null;
        foreach (var stat in stats)
        {
            if (group != stat.Group)
            {
                group = stat.Group;
                AddChild(new Label
                {
                    Text = Loc.GetString($"wg-body-rig-stats-{stat.Group.ToString().ToLowerInvariant()}"),
                    StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
                });
            }

            AddChild(Row(stat));
        }
    }

    /// <summary>Takes off all that is listed, for a sentence or nothing.</summary>
    private void Clear(string? loc)
    {
        _stats.Clear();
        RemoveAllChildren();
        if (loc == null)
            return;

        var note = new RichTextLabel { HorizontalExpand = true };
        note.SetMessage(Loc.GetString(loc));
        AddChild(note);
    }

    private static Control Row(BodyRigStat stat)
    {
        var loc = $"wg-body-rig-stat-{stat.Id}";
        var name = Loc.GetString(loc, ("name", stat.Name));
        var value = new Label { Text = Loc.GetString($"{loc}-value", Arguments(stat)) };
        switch (stat.Tone)
        {
            case BodyRigStatTone.Better:
                value.AddStyleClass("Good");
                break;
            case BodyRigStatTone.Worse:
                value.AddStyleClass("Danger");
                break;
        }

        return new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            HorizontalExpand = true,
            // Controls get no tooltip otherwise.
            MouseFilter = MouseFilterMode.Pass,
            ToolTip = $"{name}: {Loc.GetString($"{loc}-tooltip", Arguments(stat))}",
            Children = { new Label { Text = name, ClipText = true, HorizontalExpand = true }, value },
        };
    }

    private static (string, object)[] Arguments(BodyRigStat stat)
    {
        return new (string, object)[]
        {
            ("number", Rounded(Math.Abs(stat.Number))),
            ("sign", stat.Number < 0 ? "minus" : "plus"),
            ("extra", Rounded(stat.Extra)),
            ("name", stat.Name),
        };
    }

    /// <summary>A number with two decimals at most. A float would get its rounding error back as Fluent widens it.</summary>
    private static double Rounded(float number)
    {
        return Math.Round((double) number, 2);
    }
}
