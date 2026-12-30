#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Contracts;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Encounters;
using Content.Server.GameTicking.Presets;
using Content.Shared.Anomaly.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Repairable;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>
/// Every contract template can be posted as written: its strings exist, its goods resolve, have a name and don't ask for a
/// filled variant of something a lathe prints empty, its bounty
/// targets are manual encounters with no warrant of their own, and its wrecks and cargo exist. Every contractor has work
/// and every category but Planetary is offered somewhere.
/// </summary>
[TestFixture]
[TestOf(typeof(WGContractPrototype))]
public sealed class ContractPrototypeTest
{
    [Test]
    public async Task EveryContractTemplateIsValid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ProtoMan;
        var loc = server.ResolveDependency<ILocalizationManager>();
        var factory = server.ResolveDependency<IComponentFactory>();
        var resources = server.ResolveDependency<IResourceManager>();

        await server.WaitAssertion(() =>
        {
            var problems = new List<string>();
            void Check(bool ok, string id, string what)
            {
                if (!ok)
                    problems.Add($"{id}: {what}");
            }

            var contracts = protos.EnumeratePrototypes<WGContractPrototype>().ToList();
            Assert.That(contracts, Has.Count.GreaterThanOrEqualTo(40), "The board should have plenty of work.");

            // What lathes print, for goods lines that name a filled variant of a printed item.
            var printed = protos.EnumeratePrototypes<LatheRecipePrototype>().Select(r => r.Result?.Id).OfType<string>().ToHashSet();

            foreach (var contractor in protos.EnumeratePrototypes<WGContractorPrototype>())
            {
                Check(loc.HasString(contractor.Name) && loc.HasString(contractor.Description) && loc.HasString(contractor.Employer),
                    contractor.ID, "missing strings");
                Check(contractor.Stations.Count > 0, contractor.ID, "no stations");
                Check(contracts.Any(c => c.Contractor == contractor.ID), contractor.ID, "no contracts");
                Check(contractor.Companies.All(c => protos.HasIndex(c)), contractor.ID, "unknown company");
                Check(contractor.Drift >= 0, contractor.ID, "negative drift");
                Check(contractor.Board == WGContractBoards.Central || protos.EnumeratePrototypes<EntityPrototype>().Any(e =>
                        e.TryComp<WGContractBoardComponent>(out var board, factory) && board.Board == contractor.Board),
                    contractor.ID, $"no board entity posts for board {contractor.Board}");
            }

            foreach (var faction in protos.EnumeratePrototypes<WGContractFactionPrototype>())
            {
                Check(faction.Companies.Count > 0 && faction.Companies.All(c => protos.HasIndex(c)), faction.ID, "unknown or no companies");
            }

            // Planetary and Story are lists of other categories' work, so no template needs them.
            foreach (var category in System.Enum.GetValues<WGContractCategory>())
            {
                if (category is not (WGContractCategory.Planetary or WGContractCategory.Story))
                    Check(contracts.Any(c => c.Category == category), category.ToString(), "nothing offered in this category");
            }

            // Stories: each chapter a weight 0 template, in one story only, and every string there.
            var chapters = new HashSet<string>();
            foreach (var story in protos.EnumeratePrototypes<WGContractStoryPrototype>())
            {
                Check(loc.HasString(story.Name) && loc.HasString(story.Description) && loc.HasString(story.Ending), story.ID, "missing strings");
                Check(protos.HasIndex(story.Contractor), story.ID, "unknown contractor");
                Check(story.Chapters.Count > 0, story.ID, "no chapters");
                Check(story.Reward >= 0 && story.NewcomerHours >= 0f, story.ID, "negative reward or newcomer hours");
                foreach (var chapter in story.Chapters)
                {
                    Check(loc.HasString(chapter.Title), story.ID, $"missing chapter title {chapter.Title}");
                    Check(chapter.Debrief is not { } debrief || loc.HasString(debrief), story.ID, $"missing debrief {chapter.Debrief}");
                    Check(protos.TryIndex(chapter.Contract, out var template) && template.Weight <= 0f && template.FollowUp == null, story.ID,
                        $"chapter {chapter.Contract} must exist, have weight 0 and no follow-up, so it is only posted as a chapter");
                    Check(chapters.Add(chapter.Contract), story.ID, $"chapter {chapter.Contract} is in another story or twice");
                    Check(chapter.Copies >= 1 && chapter.Needed >= 1, story.ID, "a chapter needs at least one copy, and one done");
                    Check(chapter.Announce is not { } announce || loc.HasString(announce), story.ID, $"missing announcement {chapter.Announce}");
                    Check(chapter.Done is not { } done || loc.HasString(done), story.ID, $"missing done line {chapter.Done}");
                    CheckRewards(story.ID, chapter.Rewards);
                }

                CheckRewards(story.ID, story.Rewards);
                Check(!(story.Sector && story.Admin), story.ID, "a sector event is run by admins already, so it can't also be granted");
                Check(!story.Sector || story.NewcomerHours <= 0f && story.Requires.From == 0 && story.Requires.After.Count == 0, story.ID,
                    "a sector event is for anyone, so it takes no newcomer hours or requirements");
                foreach (var before in story.Requires.After)
                {
                    Check(protos.TryIndex(before, out var earlier) && !earlier.Sector && before != story.ID, story.ID,
                        $"requires {before}, which is not another personal story");
                }
            }

            foreach (var callIn in protos.EnumeratePrototypes<WGContractCallInPrototype>())
            {
                Check(callIn.Story is not { } needed || protos.TryIndex(needed, out var story) && !story.Sector, callIn.ID,
                    $"opens with story {callIn.Story}, which is not a personal story");
            }

            void CheckRewards(string id, WGContractStoryRewards rewards)
            {
                Check(rewards.Thalers >= 0 && rewards.Favours >= 0, id, "negative reward");
                foreach (var (contractor, points) in rewards.Standing)
                {
                    Check(protos.HasIndex(contractor) && points != 0, id, $"standing reward with {contractor} is unknown or nothing");
                }

                foreach (var item in rewards.Items)
                {
                    Check(protos.HasIndex<EntityPrototype>(item.Id) && item.Amount >= 1, id, $"reward item {item.Id} is unknown or none");
                }
            }

            foreach (var contract in contracts)
            {
                var id = contract.ID;
                Check(loc.HasString(contract.Title) && loc.HasString(contract.Briefing), id, "missing title or briefing");
                Check(contract.Tier is >= 1 and <= 5, id, "tier out of 1-5");
                Check(contract.Reward.X > 0 && contract.Reward.X <= contract.Reward.Y, id, "bad reward range");
                Check(contract.Minutes > 0 && contract.Deposit >= 0, id, "bad time or deposit");
                Check(contract.Tier > 1 || contract.Deposit <= 500, id, "a tier 1 contract should cost a new player little or nothing");
                Check(contract.Harms.Keys.All(h => protos.HasIndex(h) && h != contract.Contractor), id, "harms an unknown contractor or its own");
                Check(contract.Credits == 0 || contract.CreditEntity is { } credit && protos.HasIndex<EntityPrototype>(credit), id,
                    "credits without a credit entity");
                Check(contract.MinCrew is >= 1 and <= 8, id, "minimum crew out of 1-8");
                Check(contract.FollowUp is not { } followUp || protos.TryIndex(followUp, out var next) && next.Weight <= 0f, id,
                    "a follow-up must exist and have weight 0, so it is only posted as a follow-up");
                Check(contract.CrewBonus is >= 0f and <= 1f, id, "crew bonus out of 0-1");

                // Depth: bonuses and complications pay a sane share; each complication can fire where it is set.
                Check(contract.Bonuses.All(b => b.Pay is > 0f and <= 1f), id, "a bonus pays outside 0-1 of the reward");
                Check(contract.Bonuses.OfType<WGContractBonusFast>().All(b => b.Share is > 0f and < 1f), id, "a fast bonus's share is outside 0-1");
                Check(contract.Bonuses.OfType<WGContractBonusIntact>().All(intact => intact.Pay > 0f && contract.Objective is WGContractCourier courier
                    && protos.Index<EntityPrototype>(courier.Package).TryComp<Content.Shared.Damage.DamageableComponent>(out _, factory)), id,
                    "an undamaged bonus on cargo that cannot take damage");
                foreach (var twist in contract.Twists)
                {
                    Check(loc.HasString(twist.Message), id, $"missing complication message {twist.Message}");
                    Check(twist.Chance is > 0f and <= 1f && twist.Pay is >= 0f and <= 1f, id, "a complication's chance or pay is outside 0-1");
                    switch (twist)
                    {
                        case WGContractTwistAmbush ambush:
                            Check(protos.HasIndex(ambush.Encounter), id, $"an ambush brings unknown encounter {ambush.Encounter}");
                            // A copy of the target looks just like it, but only the original counts for the bounty.
                            Check(contract.Objective is not WGContractBounty targeted || !targeted.Encounters.Contains(ambush.Encounter), id,
                                "an ambush brings an encounter the bounty may roll as its target; name a different one");
                            // Friends join the target's formation side for side, so they need a bounty and a side in common with it.
                            Check(!ambush.Friends || contract.Objective is WGContractBounty friendly
                                  && protos.TryIndex(ambush.Encounter, out var friendsProto) && friendly.Encounters.All(t => protos.TryIndex(t, out var targetProto)
                                      && targetProto.Ships.Select(ship => ship.Side).Intersect(friendsProto.Ships.Select(ship => ship.Side)).Any()), id,
                                "the target's friends must come to a bounty and share a side with every target it may roll");
                            Check(ambush.At == WGContractTwistPlace.Site || contract.Objective is WGContractCourier, id,
                                "an ambush at the destination on work with no destination");
                            Check(contract.Objective.Planet == null, id, "a ship ambush on planetside work");
                            break;
                        case WGContractTwistTrap trap:
                            Check(trap.Spawns.Count > 0 && trap.Spawns.All(t => protos.HasIndex<EntityPrototype>(t.Entity)), id,
                                "a trap with nothing or unknown things to set");
                            Check(contract.Objective.Planet == null, id, "a wreck trap on planetside work");
                            break;
                    }
                }

                Check(contract.Rival is not { } buyer || protos.HasIndex(buyer.Contractor) && buyer.Contractor != contract.Contractor
                    && buyer.Pay > 1f && buyer.Cost >= 0, id, "a rival buyer unknown, the client itself, or paying no more");
                Check(contract.Rival == null || contract.Objective is WGContractSupply or WGContractRecovery or WGContractCourier, id,
                    "a rival buyer on work with no cargo to sell");
                // A rival whose station every destination shares could never be sold to.
                Check(contract.Rival is not { } rivalBuyer || contract.Objective is not WGContractCourier { Destinations.Count: > 0 } courierTo
                      || !protos.TryIndex(rivalBuyer.Contractor, out var rivalContractor)
                      || courierTo.Destinations.Any(d => protos.TryIndex(d, out var to) && !to.Stations.Intersect(rivalContractor.Stations).Any()), id,
                    "a rival buyer at the only stations its cargo goes to");
                // Stages: each one an objective that can run as a stage, in open space, named, the shares within the reward.
                if (contract.Objective is WGContractStages stages)
                {
                    Check(stages.Stages.Count >= 2, id, "a staged contract with fewer than two stages");
                    Check(stages.Stages.All(s => loc.HasString(s.Name)), id, "a stage with no name");
                    Check(!stages.Stages[0].SameArea, id, "the first stage has no stage before it to share an area with");
                    // A kept area was placed without the Lattice clearance, so a site asking for one may find no room in it.
                    Check(stages.Stages.All(s => !s.SameArea
                            || s.Objective is not (WGContractBounty { LatticeClearance: > 0f } or WGContractPicket { LatticeClearance: > 0f })), id,
                        "a stage worked in the area before it that asks for room outside the Lattice's ring; set latticeClearance: 0");
                    Check(stages.Stages.All(s => s.Objective is WGContractCourier or WGContractSupply or WGContractBounty or WGContractRecovery
                        or WGContractSurvey or WGContractClear or WGContractRepair or WGContractDownload or WGContractInspect or WGContractSweep
                        or WGContractDeploy or WGContractPicket or WGContractTow && s.Objective.Planet == null), id,
                        "a stage whose objective cannot run as a stage, or one planetside");
                    Check(stages.Stages.All(s => s.Pay >= 0f) && stages.Stages.Sum(s => s.Pay) <= 1.0001f
                        && Enumerable.Range(0, stages.Stages.Count).Sum(i => WGContractSystem.StageShare(stages, i)) is > 0.999f and < 1.001f, id,
                        "stage shares that do not add up to the whole reward");
                    Check(contract.Rival == null, id, "a rival buyer on a staged contract");
                }

                Check(contract.Clues is not { } clues || clues.Radius > clues.Exact && clues.Every > 0f && clues.Shrink is > 0f and < 1f
                    && contract.Objective is WGContractBounty or WGContractPicket or WGContractRecovery, id,
                    "clues that never narrow, or on work with no target to search for");
                foreach (var required in contract.Requires)
                {
                    Check((required.Entity is { } entity ? protos.HasIndex<EntityPrototype>(entity) : required.Tag is { } tag
                            && protos.HasIndex(tag)) && loc.HasString(required.Name), id,
                        $"unknown required item {required.Entity}{required.Tag} or its name");
                }

                foreach (var preset in contract.ExcludePresets)
                {
                    Check(protos.HasIndex<GamePresetPrototype>(preset), id, $"unknown game preset {preset}");
                }

                void CheckWrecks(List<ResPath> wrecks)
                {
                    Check(wrecks.Count > 0 || contract.Objective.Planet != null, id, "no wrecks");
                    foreach (var wreck in wrecks)
                    {
                        Check(resources.ContentFileExists(wreck), id, $"missing wreck {wreck}");
                    }
                }

                void CheckInfestation(List<WGContractSpawn> infestation)
                {
                    foreach (var spawn in infestation)
                    {
                        Check(protos.HasIndex<EntityPrototype>(spawn.Entity), id, $"unknown infestation {spawn.Entity}");
                        Check(spawn.Count.X >= 0 && spawn.Count.X <= spawn.Count.Y, id, "bad infestation count");
                    }
                }

                if (contract.Objective.Planet is { } planet)
                {
                    Check(contract.Objective is WGContractRecovery or WGContractClear or WGContractRepair or WGContractDownload
                        or WGContractInspect or WGContractSurvey or WGContractConstruct or WGContractSweep or WGContractSupply, id,
                        "this objective can't run on a planet");
                    Check(planet.Hostiles.X >= 0 && planet.Hostiles.X <= planet.Hostiles.Y, id, "bad planet hostile count");
                    foreach (var world in planet.Worlds)
                    {
                        Check(!WGContractSystem.ExcludedWorlds.Contains(world.Id), id, $"{world} takes no contracts");
                        Check(protos.EnumeratePrototypes<WGContractWorldFaunaPrototype>().Any(f => f.World == world), id,
                            $"{world} has no fauna pool, so it would never be picked");
                    }
                }

                switch (contract.Objective)
                {
                    case WGContractResponse:
                        Check(contract.Weight == 0, id, "response without a live target");
                        break;
                    case WGContractFence fence:
                        Check(fence.Count > 0, id, "no freight requested");
                        break;
                    case WGContractCourier courier:
                        Check(protos.HasIndex<EntityPrototype>(courier.Package), id, $"unknown package {courier.Package}");
                        Check(courier.Count.X >= 1 && courier.Count.X <= courier.Count.Y, id, "bad package count");
                        Check(courier.Destinations.All(d => protos.HasIndex(d)), id, "unknown destination contractor");
                        Check(courier.From != courier.To || courier.From == WGContractEnd.Other, id, "goes nowhere");
                        Check(contract.Category is WGContractCategory.Delivery or WGContractCategory.Hauling, id, "courier outside Delivery or Hauling");
                        break;
                    case WGContractSupply supply:
                        Check(supply.Goods.Count > 0 && supply.Pick <= supply.Goods.Count, id, "bad goods list");
                        Check(protos.HasIndex<EntityPrototype>(supply.Crate), id, "unknown crate");
                        foreach (var goods in supply.Goods)
                        {
                            var kinds = new[] { goods.Stack != null, goods.Entity != null, goods.Tag != null, goods.Component != null, goods.Ammo }.Count(k => k);
                            Check(kinds == 1, id, "a goods line needs exactly one of stack, entity, tag, component or ammo");
                            Check(goods.Count.X >= 1 && goods.Count.X <= goods.Count.Y, id, "bad goods count");
                            Check(goods.Stack == null || protos.HasIndex<StackPrototype>(goods.Stack.Value), id, $"unknown stack {goods.Stack}");
                            Check(goods.Entity == null || protos.HasIndex<EntityPrototype>(goods.Entity.Value), id, $"unknown entity {goods.Entity}");
                            Check(!goods.Exact || goods.Entity != null, id, "an exact order must specify an entity");
                            // An ordinary line accepts the printed parent and its children. A collector can require a specific variant.
                            if (!goods.Exact && goods.Entity is { } entity && !printed.Contains(entity.Id)
                                && protos.EnumerateParents<EntityPrototype>(entity.Id).FirstOrDefault(p => printed.Contains(p.ID)) is { } blank)
                                Check(false, id, $"asks for {entity.Id}, which no lathe prints; name {blank.ID}, which lathes print and which takes both");
                            Check(goods.Component == null || factory.TryGetRegistration(goods.Component, out _), id, $"unknown component {goods.Component}");
                            Check(goods.Stack != null || goods.Entity != null || goods.Name != null && goods.Value != null, id,
                                "a tag, component or ammo line needs a name and a value");
                            Check(goods.Name == null || loc.HasString(goods.Name.Value), id, "missing goods name string");
                        }
                        break;
                    case WGContractBounty bounty:
                        Check(bounty.Encounters.Count > 0, id, "no targets");
                        Check(bounty.MinDistance > 0 && bounty.MinDistance <= bounty.MaxDistance, id, "bad range");
                        foreach (var target in bounty.Encounters)
                        {
                            if (!protos.TryIndex(target, out var encounter))
                            {
                                Check(false, id, $"unknown target {target}");
                                continue;
                            }

                            Check(encounter.Start == WGEncounterStart.Manual, id, $"{target} could be scheduled on its own");
                            Check(encounter.Bounty == null, id, $"{target} posts a warrant and would pay twice");
                            Check(encounter.Duration >= contract.Minutes * 60f, id, $"{target} ends before the contract's clock");
                        }
                        break;
                    case WGContractEscort escort:
                        Check(escort.Encounters.Count > 0, id, "no escort runs");
                        Check(escort.Destinations.All(d => protos.HasIndex(d)), id, "unknown destination contractor");
                        foreach (var run in escort.Encounters)
                        {
                            if (!protos.TryIndex(run, out var encounter))
                            {
                                Check(false, id, $"unknown escort run {run}");
                                continue;
                            }

                            Check(encounter.Start == WGEncounterStart.Manual && encounter.Bounty == null, id, $"{run} must be manual with no warrant");
                            Check(encounter.Route != null && encounter.StartRadius > 0f, id, $"{run} needs a route and a rendezvous");
                            Check(encounter.Ships.Any(s => s.Key == escort.Ship && s.FlyRoute), id, $"{run} has no ship '{escort.Ship}' flying the route");
                            Check(encounter.Duration >= contract.Minutes * 60f, id, $"{run} ends before the contract's clock");
                        }
                        break;
                    case WGContractRecovery recovery:
                        Check(protos.HasIndex<EntityPrototype>(recovery.Item), id, "unknown item");
                        Check(recovery.To != WGContractEnd.Other, id, "a recovery goes to its contractor or the board");
                        CheckWrecks(recovery.Wrecks);
                        CheckInfestation(recovery.Infestation);
                        Check(recovery.Count.X >= 1 && recovery.Count.X <= recovery.Count.Y, id, "bad count");
                        Check(recovery.PerUnlockedNode == 0 || recovery.Count.Y == 1, id, "artifact pay counts one find only");
                        break;
                    case WGContractSurvey survey:
                        CheckWrecks(survey.Wrecks);
                        CheckInfestation(survey.Infestation);
                        Check(survey.Count.X >= 1 && survey.Count.X <= survey.Count.Y, id, "bad anomaly count");
                        Check(contract.Category == WGContractCategory.Science, id, "survey outside Science");
                        foreach (var anomaly in survey.Anomalies)
                        {
                            Check(protos.TryIndex(anomaly, out var anomalyProto) && anomalyProto.TryComp<AnomalyComponent>(out _, factory), id,
                                $"{anomaly} is not an anomaly");
                        }
                        break;
                    case WGContractTow tow:
                        CheckWrecks(tow.Wrecks);
                        CheckInfestation(tow.Infestation);
                        Check(tow.Range > 0f && tow.MinDistance <= tow.MaxDistance, id, "bad range");
                        Check(contract.Category == WGContractCategory.Salvage, id, "tow outside Salvage");
                        Check(contract.Requires.Count > 0, id, "a tow should require a tow kit");
                        break;
                    case WGContractMailRun mail:
                        Check(protos.HasIndex<EntityPrototype>(mail.Package), id, "unknown package");
                        Check(mail.Stops.X >= 2 && mail.Stops.X <= mail.Stops.Y, id, "a mail run needs two stops or more");
                        Check(contract.Category == WGContractCategory.Delivery, id, "mail run outside Delivery");
                        break;
                    case WGContractSweep sweep:
                        Check(sweep.Points.X >= 1 && sweep.Points.X <= sweep.Points.Y && sweep.Range > 0f, id, "bad points");
                        Check(sweep.MinDistance > 0 && sweep.MinDistance <= sweep.MaxDistance, id, "bad range");
                        CheckInfestation(sweep.Ambush);
                        Check(protos.HasIndex<EntityPrototype>(sweep.Cache), id, "unknown cache");
                        Check(sweep.Planet == null || sweep.RoadSpacing >= WGContractSystem.MinRoadSpacing, id, "road points too close");
                        break;
                    case WGContractClear clear:
                        CheckWrecks(clear.Wrecks);
                        CheckInfestation(clear.Infestation);
                        CheckInfestation(new List<WGContractSpawn> { clear.Targets });
                        Check(clear.Targets.Count.X >= 1, id, "nothing to clear");
                        break;
                    case WGContractRepair repair:
                        CheckWrecks(repair.Wrecks);
                        CheckInfestation(repair.Infestation);
                        Check(protos.TryIndex(repair.Device, out var device) && device.TryComp<ItemSlotsComponent>(out _, factory)
                              && device.TryComp<RepairableComponent>(out _, factory), id,
                            "the device needs item slots and to be repairable");
                        break;
                    case WGContractDownload download:
                        CheckWrecks(download.Wrecks);
                        CheckInfestation(download.Waves);
                        Check(protos.HasIndex<EntityPrototype>(download.Terminal) && download.Duration > System.TimeSpan.Zero, id, "bad terminal");
                        Check(download.Duration.TotalMinutes < contract.Minutes, id, "the download outlasts the contract");
                        break;
                    case WGContractInspect inspect:
                        CheckWrecks(inspect.Wrecks);
                        CheckInfestation(inspect.Crew);
                        Check(protos.HasIndex<EntityPrototype>(inspect.Cargo), id, "unknown cargo");
                        break;
                    case WGContractOperation operation:
                        CheckWrecks(operation.Wrecks);
                        CheckInfestation(operation.Infestation);
                        Check(protos.HasIndex<EntityPrototype>(operation.Item), id, "unknown item");
                        Check(contract.Requires.Count > 0, id, "an operation tows, so it should require a tow kit");
                        foreach (var anomaly in operation.Anomalies)
                        {
                            Check(protos.TryIndex(anomaly, out var anomalyProto) && anomalyProto.TryComp<AnomalyComponent>(out _, factory), id,
                                $"{anomaly} is not an anomaly");
                        }
                        break;
                    case WGContractDeploy deploy:
                        Check(protos.HasIndex<EntityPrototype>(deploy.Buoy), id, "unknown buoy");
                        Check(deploy.Points.X >= 1 && deploy.Points.X <= deploy.Points.Y && deploy.Range > 0f, id, "bad points");
                        Check(deploy.MinDistance > 0 && deploy.MinDistance <= deploy.MaxDistance, id, "bad range");
                        break;
                    case WGContractPicket picket:
                        Check(picket.Encounters.Count > 0, id, "no raiders");
                        Check(picket.MinDistance > 0 && picket.MinDistance <= picket.MaxDistance && picket.Range > 0f, id, "bad range");
                        Check(picket.Duration.TotalMinutes < contract.Minutes, id, "the picket outlasts the contract");
                        foreach (var raiders in picket.Encounters)
                        {
                            Check(protos.TryIndex(raiders, out var encounter) && encounter.Start == WGEncounterStart.Manual
                                  && encounter.Bounty == null, id, $"{raiders} is unknown, scheduled on its own or posts a warrant");
                        }
                        break;
                    case WGContractConstruct construct:
                        Check(construct.Planet != null, id, "a construction needs a planet site");
                        Check(construct.Kits.Count > 0, id, "no kits");
                        foreach (var kit in construct.Kits)
                        {
                            Check(protos.TryIndex(kit.Entity, out var kitProto) && kitProto.TryComp<WGContractKitComponent>(out var unfold, factory)
                                  && protos.HasIndex<EntityPrototype>(unfold.Unfold), id, $"{kit.Entity} is not a kit that unfolds into something");
                            Check(kit.Count.X >= 1 && kit.Count.X <= kit.Count.Y, id, "bad kit count");
                        }
                        break;
                    case WGContractHunt hunt:
                        Check(factory.TryGetRegistration(hunt.Component, out _), id, $"unknown quarry component {hunt.Component}");
                        Check(hunt.PerWorth >= 0 && hunt.MaxWorth >= 1 && hunt.MinWorth <= hunt.MaxWorth, id, "bad pay per worth");
                        Check(hunt.Planet == null, id, "a hunt is bound to its quarry, not a planet site");
                        break;
                    case WGContractErrand errand:
                        Check(protos.HasIndex<EntityPrototype>(errand.Package), id, $"unknown package {errand.Package}");
                        Check(errand.Count.X >= 1 && errand.Count.X <= errand.Count.Y, id, "bad package count");
                        Check(errand.Range > 0f && errand.MinDistance >= 0f, id, "bad range or distance");
                        Check(errand.Planet == null, id, "an errand is done on foot aboard a station");
                        break;
                    case WGContractPests pests:
                        Check(pests.Mobs.Count > 0 && pests.Mobs.All(mob => protos.HasIndex<EntityPrototype>(mob)), id, "unknown or no vermin");
                        Check(pests.Count.X >= 1 && pests.Count.X <= pests.Count.Y, id, "bad vermin count");
                        Check(pests.Planet == null, id, "vermin are loose aboard a station");
                        break;
                    case WGContractLaunch launch:
                        Check(launch.Distance > 0f && launch.Planet == null, id, "a first flight needs a distance and no planet");
                        break;
                    case WGContractLanding landing:
                        Check(landing.Planet == null, id, "a first landing goes to any world, not a planet site");
                        break;
                    case WGContractStages:
                        // Its stages are checked above, with the rest of a contract's depth.
                        break;
                    default:
                        Check(false, id, "objective the board cannot run");
                        break;
                }
            }

            // Carcinoma is a quarantined death world: no pool, so no contract can ever be posted there.
            Check(WGContractSystem.ExcludedWorlds.Contains("WGSurfaceCarcinoma"), "ExcludedWorlds", "Carcinoma must be excluded");
            foreach (var fauna in protos.EnumeratePrototypes<WGContractWorldFaunaPrototype>())
            {
                Check(protos.HasIndex(fauna.World), fauna.ID, $"unknown world {fauna.World}");
                Check(!WGContractSystem.ExcludedWorlds.Contains(fauna.World.Id), fauna.ID, $"{fauna.World} takes no contracts");
                Check(fauna.Light.Count > 0, fauna.ID, "no common hostiles");
                foreach (var mob in fauna.Light.Concat(fauna.Heavy).Concat(fauna.Boss))
                {
                    Check(protos.TryIndex(mob, out var mobProto) && mobProto.TryComp<Content.Shared.Mobs.Components.MobStateComponent>(out _, factory),
                        fauna.ID, $"{mob} is not a mob");
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A crew's slots double the crew they need each, starting at one; only bad standing drifts toward neutral.</summary>
    [Test]
    public void SlotsAndDrift()
    {
        Assert.That(new[] { 1, 2, 3, 4, 7, 8, 16 }.Select(WGContractSystem.SlotsFor), Is.EqualTo(new[] { 1, 2, 2, 3, 3, 4, 5 }));
        Assert.That(WGContractSystem.NextSlotAt(1), Is.EqualTo(2));
        Assert.That(WGContractSystem.NextSlotAt(5), Is.EqualTo(8));
        // Good standing is kept; bad standing recovers toward neutral and stops there.
        Assert.That(WGContractSystem.Drifted(5, 1), Is.EqualTo(5));
        Assert.That(WGContractSystem.Drifted(0, 1), Is.EqualTo(0));
        Assert.That(WGContractSystem.Drifted(-3, 2), Is.EqualTo(-1));
        Assert.That(WGContractSystem.Drifted(-1, 3), Is.EqualTo(0));

        // Crew pay: the bonus counts crewmates past the minimum, at most four of them.
        var mining = new WGContractPrototype { MinCrew = 1, CrewBonus = 0.5f };
        Assert.That(WGContractSystem.CrewPool(10000, mining, 1), Is.EqualTo(10000));
        Assert.That(WGContractSystem.CrewPool(10000, mining, 3), Is.EqualTo(20000));
        Assert.That(WGContractSystem.CrewPool(10000, mining, 9), Is.EqualTo(30000), "The bonus should stop at four extra crewmates.");
        var bulk = new WGContractPrototype { MinCrew = 3, CrewBonus = 0.35f };
        Assert.That(WGContractSystem.CrewPool(40000, bulk, 3), Is.EqualTo(40000));
        Assert.That(WGContractSystem.CrewPool(40000, bulk, 4), Is.EqualTo(54000));
        Assert.That(WGContractSystem.CrewPool(10000, new WGContractPrototype(), 4), Is.EqualTo(10000), "No bonus, no growth.");
    }

    /// <summary>Standing, favours and the most held are stored per character and contractor, and a second save updates the row.</summary>
    [Test]
    public async Task StandingIsStored()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<Content.Server.Database.IServerDbManager>();
        var user = System.Guid.NewGuid();
        await db.SetContractStandingAsync(user, "Stored Contractor", "WGContractorMMC", 4, 7, 1, 4);
        await db.SetContractStandingAsync(user, "Stored Contractor", "WGContractorMMC", -2, 8, 2, 400);
        await db.SetContractStandingAsync(user, "Other Character", "WGContractorMMC", 9, 8, 0, 9);
        var stored = await db.GetContractStandingAsync(user, "Stored Contractor");
        Assert.That(stored, Has.Count.EqualTo(1));
        Assert.That(stored[0].Points, Is.EqualTo(-2));
        Assert.That(stored[0].LastRound, Is.EqualTo(8));
        Assert.That(stored[0].Favours, Is.EqualTo(2));
        Assert.That(stored[0].Peak, Is.EqualTo(400));
        await pair.CleanReturnAsync();
    }
}
