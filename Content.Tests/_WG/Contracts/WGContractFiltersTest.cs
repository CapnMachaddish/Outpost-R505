using Content.Client._WG.Contracts;
using Content.Shared._WG.Contracts;
using NUnit.Framework;

namespace Content.Tests._WG.Contracts;

/// <summary>What the contract board's search finds.</summary>
[TestFixture]
[TestOf(typeof(WGContractFilters))]
public sealed class WGContractFiltersTest
{
    [TearDown]
    public void Clear()
    {
        WGContractFilters.Reset();
    }

    /// <summary>The search looks at the title and the contractor, whatever the case, and an empty one finds everything.</summary>
    [TestCase("", true)]
    [TestCase("  ", true)]
    [TestCase("freight", true)]
    [TestCase(" meridian ", true)]
    [TestCase("salvage", false)]
    public void SearchFindsTitleAndContractor(string search, bool found)
    {
        var contract = new WGContractView { Title = "Haul Freight", Contractor = "Meridian Freightways" };
        WGContractFilters.Search = search;
        Assert.That(WGContractFilters.Found(contract), Is.EqualTo(found));
    }
}
