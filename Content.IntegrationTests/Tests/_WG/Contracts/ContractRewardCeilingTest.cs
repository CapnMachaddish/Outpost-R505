#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Content.Server._WG.Contracts;
using Content.Shared._WG.Contracts;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>Checks fixed template shares for a tier-qualified holder before and after personal bonuses.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractRewardCeilingTest
{
    private static readonly ProtoId<WGContractStandingPrototype> StandingTable = "WGContractStanding";
    private static readonly ProtoId<WGContractPrototype> Kingpin = "WGContractHollowKingpin";

    // First jobs allow +50% at tiers 1-2. Higher tiers allow partner + regular (+28%),
    // then a further 10% on eligible wanted signers. Keep these limits independent of live tuning.
    private static readonly Dictionary<int, (int Base, int Gross, int Wanted)> Ceilings = new()
    {
        [1] = (52_500, 78_750, 78_750),
        [2] = (105_000, 157_500, 157_500),
        [3] = (175_000, 224_000, 246_400),
        [4] = (245_000, 313_600, 344_960),
        [5] = (350_000, 448_000, 492_800),
    };

    [Test]
    public async Task TemplateSharesStayWithinTierLimits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var sys = server.EntMan.System<WGContractSystem>();
            var standing = server.ProtoMan.Index(StandingTable);
            var table = new StringBuilder();
            var over = new List<string>();
            foreach (var c in server.ProtoMan.EnumeratePrototypes<WGContractPrototype>().OrderBy(c => c.Contractor.Id).ThenBy(c => c.Tier))
            {
                // BlackwireTest checks the live recovery fee, which replaces this template's placeholder.
                if (c.ID == "WGContractBlackwire")
                    continue;

                var (min, max) = Range(sys, c);
                // Planetside work pays more on the harder worlds; held to the ceiling on the hardest it may stand on.
                var hazard = sys.MaxHazardPayFor(c.Objective);
                max = (int) System.Math.Round(max * hazard);
                // The holder's pay, with the split's remainder, at every crew size up to the last that adds a bonus,
                // including a crew that shrank below the minimum after taking the job.
                var minCrew = System.Math.Max(1, c.MinCrew);
                var crew = minCrew;
                var each = 0;
                for (var n = 1; n <= minCrew + WGContractSystem.MaxBonusCrew; n++)
                {
                    var pool = WGContractSystem.CrewPool(max, c, n);
                    var shares = WGContractSystem.Shares(c, n);
                    var holderPay = pool / shares + pool % shares;
                    if (holderPay <= each)
                        continue;

                    each = holderPay;
                    crew = n;
                }

                var ranks = standing.Ranks.Where(r => r.Tier >= c.Tier).ToList();
                int BestPay(bool wanted) => ranks.Max(rank => System.Math.Max(
                    sys.CalculatePay(c, each, rank, regular: standing.RegularAt > 0, newcomer: false, wanted: wanted).Earned,
                    sys.CalculatePay(c, each, rank, regular: false, newcomer: true, wanted: wanted).Earned));

                var gross = BestPay(false);
                var wanted = BestPay(true);
                var limits = Ceilings[c.Tier];
                table.AppendLine($"{c.Contractor.Id,-30} {c.ID,-36} {c.Category,-9} T{c.Tier} {min,7}-{max,7} x{hazard:0.##} "
                    + $"crew {crew} base {each,7} gross {gross,7} wanted {wanted,7} +{c.CrewBonus:P0} dep {c.Deposit,6} {c.Minutes,3}m cr {c.Credits}");
                if (each > limits.Base || gross > limits.Gross || wanted > limits.Wanted)
                    over.Add($"{c.ID}: crew {crew}, base {each}/{limits.Base}, gross {gross}/{limits.Gross}, wanted {wanted}/{limits.Wanted}");
            }

            TestContext.Out.WriteLine(table.ToString());
            Assert.That(over, Is.Empty, string.Join("\n", over));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task KingpinWantedBonusIncludesRankAndRegularPay()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var sys = server.EntMan.System<WGContractSystem>();
            var job = server.ProtoMan.Index(Kingpin);
            var entry = sys.Rank(sys.RankForTier(job.Tier));
            var partner = sys.Rank(sys.RankOf(6000));
            Assert.That(sys.CalculatePay(job, job.Reward.Y, entry, regular: false, newcomer: false, wanted: true).Earned,
                Is.EqualTo(381_920));
            Assert.That(sys.CalculatePay(job, job.Reward.Y, partner, regular: true, newcomer: false, wanted: true).Earned,
                Is.EqualTo(436_480));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The least and most a template can be posted for.</summary>
    private static (int Min, int Max) Range(WGContractSystem sys, WGContractPrototype c)
    {
        int min = c.Reward.X, max = c.Reward.Y;
        switch (c.Objective)
        {
            case WGContractCourier k:
                min += k.PerPackage * k.Count.X + WGContractSystem.DistancePay(k.PerKilometre, 1000f);
                max += k.PerPackage * k.Count.Y + WGContractSystem.DistancePay(k.PerKilometre, 30000f);
                break;
            case WGContractSupply s:
            {
                var values = s.Goods.Select(g => (Low: sys.UnitValue(g) * g.Count.X, High: sys.UnitValue(g) * g.Count.Y)).ToList();
                var lines = s.Pick > 0 ? s.Pick : values.Count;
                var low = values.Select(v => v.Low).OrderBy(v => v).Take(lines).Sum() * s.Premium;
                var high = values.Select(v => v.High).OrderByDescending(v => v).Take(lines).Sum() * s.Premium;
                var cap = s.GoodsCap ?? c.Reward.Y;
                min += (int) System.Math.Min(low, cap) + WGContractSystem.DistancePay(s.PerKilometre, 1000f);
                max += (int) System.Math.Min(high, cap) + WGContractSystem.DistancePay(s.PerKilometre, 30000f);
                break;
            }
            case WGContractMailRun m:
                min += m.PerStop * m.Stops.X + WGContractSystem.DistancePay(m.PerKilometre, 1000f);
                max += m.PerStop * m.Stops.Y + WGContractSystem.DistancePay(m.PerKilometre, 30000f);
                break;
            case WGContractSweep w:
                min += w.PerPoint * w.Points.X;
                max += w.PerPoint * w.Points.Y;
                break;
            case WGContractDeploy d:
                min += d.PerPoint * d.Points.X;
                max += d.PerPoint * d.Points.Y;
                break;
            case WGContractRecovery { PerUnlockedNode: > 0 } r:
                // A fully analysed artifact: allow for a large node graph.
                max += r.PerUnlockedNode * 12;
                break;
            case WGContractSurvey v:
                min += v.PerAnomaly * v.Count.X;
                max += v.PerAnomaly * v.Count.Y;
                break;
            case WGContractHunt h:
                min += h.PerWorth;
                max += h.PerWorth * h.MaxWorth;
                break;
            case WGContractEscort e:
                min += WGContractSystem.DistancePay(e.PerKilometre, 1000f);
                max += WGContractSystem.DistancePay(e.PerKilometre, 30000f);
                break;
        }

        return (min, max);
    }
}
