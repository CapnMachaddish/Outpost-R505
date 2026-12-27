using System.Collections.Generic;
using Content.Client._WG.Ghost;
using NUnit.Framework;

namespace Content.Tests._WG.Ghost;

/// <summary>How an entry of the ghost menu shares its width, and how the wide table's columns are kept.</summary>
[TestFixture]
public sealed class GhostOrbitLayoutTest
{
    [Test]
    public void TheJobGivesWayBeforeTheName()
    {
        Assert.That(GhostOrbitTopLine.Share(300f, 120f, 80f, keepRemark: false), Is.EqualTo((120f, 80f)), "There is room for both.");

        var (name, job) = GhostOrbitTopLine.Share(170f, 120f, 80f, keepRemark: false);
        Assert.That(name, Is.EqualTo(120f), "The name is cut while the job still has room to give.");
        Assert.That(job, Is.LessThan(80f).And.GreaterThan(0f));

        Assert.That(GhostOrbitTopLine.Share(130f, 120f, 80f, keepRemark: false), Is.EqualTo((120f, 0f)), "A few letters of a job say nothing.");
        Assert.That(GhostOrbitTopLine.Share(90f, 120f, 80f, keepRemark: false), Is.EqualTo((90f, 0f)), "Only then is the name cut.");
        Assert.That(GhostOrbitTopLine.Share(150f, 120f, 50f, keepRemark: true).Remark, Is.EqualTo(50f), "A place keeps its distance.");
    }

    [Test]
    public void ColumnsAreReadAndWritten()
    {
        var usual = GhostOrbitTableColumns.Parse(string.Empty);
        Assert.That(usual, Does.Contain(GhostOrbitColumn.Character));
        Assert.That(usual, Does.Contain(GhostOrbitColumn.Job));
        Assert.That(usual, Does.Contain(GhostOrbitColumn.Company));
        Assert.That(GhostOrbitTableColumns.Staff(GhostOrbitColumn.Company), Is.False, "A company can be read off an ID by every ghost.");
        Assert.That(usual, Does.Not.Contain(GhostOrbitColumn.Balance), "The extra columns are for those who ask for them.");
        Assert.That(GhostOrbitTableColumns.Parse(GhostOrbitTableColumns.Write(usual)), Is.EqualTo(usual));

        Assert.That(GhostOrbitTableColumns.Parse("job, nonsense,JOB,health"),
            Is.EqualTo(new[] { GhostOrbitColumn.Character, GhostOrbitColumn.Job, GhostOrbitColumn.Health }), "Names are always there, and nothing twice.");
    }

    [Test]
    public void ColumnsMoveAndToggle()
    {
        var columns = new List<GhostOrbitColumn> { GhostOrbitColumn.Character, GhostOrbitColumn.Job, GhostOrbitColumn.Health };
        GhostOrbitTableColumns.Move(columns, GhostOrbitColumn.Health, GhostOrbitColumn.Character);
        Assert.That(columns, Is.EqualTo(new[] { GhostOrbitColumn.Health, GhostOrbitColumn.Character, GhostOrbitColumn.Job }));
        GhostOrbitTableColumns.Move(columns, GhostOrbitColumn.Health, null);
        Assert.That(columns, Is.EqualTo(new[] { GhostOrbitColumn.Character, GhostOrbitColumn.Job, GhostOrbitColumn.Health }));

        GhostOrbitTableColumns.Toggle(columns, GhostOrbitColumn.Faction);
        Assert.That(columns, Is.EqualTo(new[] { GhostOrbitColumn.Character, GhostOrbitColumn.Job, GhostOrbitColumn.Faction, GhostOrbitColumn.Health }),
            "A column comes back where it usually is.");
        GhostOrbitTableColumns.Toggle(columns, GhostOrbitColumn.Faction);
        GhostOrbitTableColumns.Toggle(columns, GhostOrbitColumn.Character);
        Assert.That(columns, Is.EqualTo(new[] { GhostOrbitColumn.Character, GhostOrbitColumn.Job, GhostOrbitColumn.Health }), "The names can't be taken away.");
    }
}
