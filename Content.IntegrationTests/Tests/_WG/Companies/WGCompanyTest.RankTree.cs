using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._WG.Companies;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Companies;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Companies;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Companies;

public sealed partial class WGCompanyTest
{
    /// <summary>Ranks branch, each branch is run from above, and the server refuses a parent outside the editor's branch.</summary>
    [Test]
    public async Task RanksBranchAndRefuseBadParents()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var company = new RankCompany(pair);
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        try
        {
            var officer = (await company.Start("Bo Officer")).Single();
            var ranks = await company.Ranks();
            var (top, member, recruit) = (ranks["Officer"], ranks["Member"], ranks["Recruit"]);
            Assert.Multiple(() =>
            {
                Assert.That(top.ParentId, Is.Null);
                Assert.That(member.ParentId, Is.EqualTo(top.Id), "A new company's ranks are one line.");
                Assert.That(recruit.ParentId, Is.EqualTo(member.Id));
            });

            await company.Request(company.Owner, company.Edit(top, permissions: top.Permissions | WGCompanyPermissions.EditRanks));
            await company.SetRank("Bo Officer", top.Id);
            var engineer = await company.AddRank("Engineer", 0);
            var mechanic = await company.AddRank("Mechanic", engineer.Id);
            Assert.Multiple(() =>
            {
                Assert.That(engineer.ParentId, Is.Null);
                Assert.That(mechanic.ParentId, Is.EqualTo(engineer.Id));
                Assert.That(company.Own.Ranks[^1].Title, Is.EqualTo("Recruit"), "A second branch doesn't change where new members start.");
            });

            // Everything an officer may not do, from an unmodified window or not.
            await company.Request(officer, company.Edit(mechanic, "Hijacked"));
            await company.Request(officer, company.Edit(recruit, parent: engineer.Id));
            await company.Request(officer, company.Edit(recruit, parent: 0));
            await company.Request(officer, company.Edit(member, parent: recruit.Id));
            await company.Request(officer, company.Edit(member, parent: member.Id));
            await company.Request(officer, company.Edit(member, parent: int.MaxValue));
            await company.Request(officer, company.Edit(top, "Self made"));
            await company.Request(officer, company.Add("Mole", engineer.Id));
            await company.Request(officer, company.Add("Rival", 0));
            await company.Request(officer, new(WGCompanyAction.RemoveRank) { CompanyId = company.Id, RankId = mechanic.Id });
            await company.Request(company.Owner, company.Edit(top, parent: recruit.Id));
            await company.Request(company.Owner, company.Edit(top, parent: int.MaxValue));
            ranks = await company.Ranks();
            Assert.Multiple(() =>
            {
                Assert.That(ranks.Keys, Is.EquivalentTo(new[] { "Officer", "Member", "Recruit", "Engineer", "Mechanic" }));
                Assert.That(ranks["Officer"].ParentId, Is.Null);
                Assert.That(ranks["Member"].ParentId, Is.EqualTo(top.Id));
                Assert.That(ranks["Recruit"].ParentId, Is.EqualTo(member.Id));
                Assert.That(ranks["Mechanic"].ParentId, Is.EqualTo(engineer.Id));
            });

            // Within the branch it all works, and a removed rank's branch moves up to its parent.
            await company.Request(officer, company.Add("Cadet", recruit.Id));
            await company.Request(officer, new(WGCompanyAction.RemoveRank) { CompanyId = company.Id, RankId = member.Id });
            await CheckBranch();
            await company.Run(() => company.Companies.Reload());
            await CheckBranch();
            await company.Request(officer, company.Edit(recruit, "Rookie"));
            Assert.That((await company.Ranks()).Keys, Does.Contain("Rookie"), "The officer still manages the rank that moved up.");

            await pair.Client.WaitAssertion(() =>
            {
                var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
                var tree = new WGCompanyRankTree();
                ui.RootControl.AddChild(tree);
                tree.Show(company.Own, -company.Id);
                tree.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
                tree.Arrange(UIBox2.FromDimensions(Vector2.Zero, tree.DesiredSize));
                var places = tree.Children.Select(child => child.Position).ToArray();
                Assert.That(places, Has.Length.EqualTo(company.Own.Ranks.Length + 1), "The owner and every rank has a button.");
                Assert.That(places, Is.Unique);
                tree.Orphan();
            });

            // The database call alone, without the system saving every rank after it.
            await company.Run(() => db.DeleteCompanyRankAsync(recruit.Id));
            await company.Run(() => company.Companies.Reload());
            ranks = await company.Ranks();
            Assert.That(ranks.Keys, Does.Not.Contain("Rookie"));
            Assert.That(ranks["Cadet"].ParentId, Is.EqualTo(top.Id), "The database moves a removed rank's children up to its parent.");

            async Task CheckBranch()
            {
                var now = await company.Ranks();
                Assert.Multiple(() =>
                {
                    Assert.That(now.Keys, Does.Not.Contain("Member"));
                    Assert.That(now["Recruit"].ParentId, Is.EqualTo(top.Id));
                    Assert.That(now["Cadet"].ParentId, Is.EqualTo(recruit.Id));
                    Assert.That(now["Mechanic"].ParentId, Is.EqualTo(engineer.Id));
                });
            }
        }
        finally
        {
            await company.Finish();
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>An officer with every permission still can't act on the ranks and members of another branch.</summary>
    [Test]
    public async Task BranchesCannotActOnEachOther()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var company = new RankCompany(pair);
        try
        {
            var officer = (await company.Start("Bo Officer", "Cy Mechanic", "Dee Recruit"))[0];
            var ranks = await company.Ranks();
            var (top, recruit) = (ranks["Officer"], ranks["Recruit"]);
            await company.Request(company.Owner, company.Edit(top, permissions: WGCompanyPermissions.All));
            await company.SetRank("Bo Officer", top.Id);
            // The other branch comes after the officer in the list, so a check that still went by order would let these through.
            var engineer = await company.AddRank("Engineer", 0);
            var mechanic = await company.AddRank("Mechanic", engineer.Id);
            var fitter = await company.AddRank("Fitter", engineer.Id);
            await company.SetRank("Cy Mechanic", mechanic.Id);
            var cy = company.Member("Cy Mechanic").Profile;
            var dee = company.Member("Dee Recruit").Profile;
            var loadout = WGCompanyLoadouts.Catalogue(pair.Server.ResolveDependency<IPrototypeManager>())[0].Loadout.ID;

            var move = new WGCompanyRequest(WGCompanyAction.MoveRank) { CompanyId = company.Id, RankId = fitter.Id, Up = true };
            var icon = new WGCompanyRequest(WGCompanyAction.SetRankIcon)
                { CompanyId = company.Id, RankId = mechanic.Id, Logo = new byte[WGCompanyPolicy.IconBytes] };
            var gear = new WGCompanyRequest(WGCompanyAction.SetRankLoadout) { CompanyId = company.Id, RankId = mechanic.Id, Loadouts = new[] { loadout } };
            var kick = new WGCompanyRequest(WGCompanyAction.Kick) { CompanyId = company.Id, Target = cy };
            await company.Request(officer, move);
            await company.Request(officer, icon);
            await company.Request(officer, gear);
            await company.Request(officer, kick);
            await company.Request(officer, new(WGCompanyAction.SetMemberRank) { CompanyId = company.Id, Target = cy, RankId = recruit.Id });
            await company.Request(officer, new(WGCompanyAction.SetMemberRank) { CompanyId = company.Id, Target = dee, RankId = fitter.Id });
            ranks = await company.Ranks();
            Assert.Multiple(() =>
            {
                Assert.That(Places(), Is.EqualTo(new[] { "Mechanic", "Fitter" }), "Another branch's ranks can't be moved.");
                Assert.That(ranks["Mechanic"].IconVersion, Is.Zero, "Another branch's icon can't be changed.");
                Assert.That(ranks["Mechanic"].Loadouts, Is.Empty, "Another branch's loadout can't be changed.");
                Assert.That(company.Own.Members.Select(entry => entry.Profile), Does.Contain(cy), "Another branch's members can't be kicked.");
                Assert.That(company.Own.Members.Single(entry => entry.Profile == cy).Rank, Is.EqualTo(mechanic.Id), "Or taken over.");
                Assert.That(company.Own.Members.Single(entry => entry.Profile == dee).Rank, Is.EqualTo(recruit.Id), "Nobody is promoted into another branch.");
            });

            // The same requests work for the owner, so it was the branch that refused them.
            await company.Request(company.Owner, move);
            await company.Request(company.Owner, icon);
            await company.Request(company.Owner, gear);
            await company.Request(company.Owner, kick);
            ranks = await company.Ranks();
            Assert.Multiple(() =>
            {
                Assert.That(Places(), Is.EqualTo(new[] { "Fitter", "Mechanic" }));
                Assert.That(ranks["Mechanic"].IconVersion, Is.GreaterThan(0));
                Assert.That(ranks["Mechanic"].Loadouts, Is.EqualTo(new[] { loadout }));
                Assert.That(company.Own.Members.Select(entry => entry.Profile), Does.Not.Contain(cy));
            });

            string[] Places() => company.Own.Ranks.Where(rank => rank.ParentId == engineer.Id).Select(rank => rank.Title).ToArray();
        }
        finally
        {
            await company.Finish();
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>One company for the rank tests: sends requests as its players and reads it back as the owner's client gets it.</summary>
    private sealed class RankCompany(TestPair pair)
    {
        public readonly WGCompanySystem Companies = pair.Server.System<WGCompanySystem>();
        public readonly ICommonSession Owner = pair.Player!;
        private readonly WGCompanyClientSystem _client = pair.Client.System<WGCompanyClientSystem>();
        private readonly IServerPreferencesManager _preferences = pair.Server.ResolveDependency<IServerPreferencesManager>();
        private HumanoidCharacterProfile _original;
        private int _slot;
        private int? _id;

        public int Id => _id!.Value;

        /// <summary>The company as last sent to the owner; <see cref="Ranks"/> fetches it.</summary>
        public WGCompanyDetail Own => _client.State!.Own!;

        /// <summary>Makes the company and has one player join it for each name.</summary>
        public async Task<ICommonSession[]> Start(params string[] names)
        {
            _slot = _preferences.GetPreferences(Owner.UserId).SelectedCharacterIndex;
            _original = (HumanoidCharacterProfile) _preferences.GetPreferences(Owner.UserId).SelectedCharacter;
            var players = await pair.Server.AddDummySessions(names.Length);
            await WaitFor(() => Companies.Loaded && players.All(player => player.Status == SessionStatus.InGame &&
                _preferences.HavePreferencesLoaded(player)));
            await pair.Server.WaitPost(() =>
            {
                _preferences.SetProfile(Owner.UserId, _slot, _original.WithName("Ada Owner").WithBankBalance(10000)).Wait();
                for (var i = 0; i < names.Length; i++)
                {
                    var prefs = _preferences.GetPreferences(players[i].UserId);
                    _preferences.SetProfile(players[i].UserId, prefs.SelectedCharacterIndex,
                        ((HumanoidCharacterProfile) prefs.SelectedCharacter).WithName(names[i])).Wait();
                }
            });
            await Request(Owner, new(WGCompanyAction.Create) { Name = "Branch Works", Tag = "TREE" });
            await pair.Server.WaitPost(() => _id = Companies.FindCompany("TREE"));
            Assert.That(_id, Is.Not.Null);
            foreach (var player in players)
            {
                await Request(Owner, new(WGCompanyAction.Invite) { CompanyId = Id, TargetUser = player.UserId });
                await Request(player, new(WGCompanyAction.AcceptInvite) { CompanyId = Id });
            }
            return players;
        }

        public async Task Finish()
        {
            if (_id is { } left)
                await pair.Server.WaitPost(() => Companies.AdminDisband(left));
            await Run(() => Companies.Flush());
            if (_original != null)
                await pair.Server.WaitPost(() => _preferences.SetProfile(Owner.UserId, _slot, _original).Wait());
            await pair.Server.RemoveAllDummySessions();
        }

        public WGCompanyRequest Edit(WGCompanyRank rank, string name = null, WGCompanyPermissions? permissions = null, int? parent = null) =>
            new(WGCompanyAction.UpsertRank)
            {
                CompanyId = Id, RankId = rank.Id, ParentId = parent, Name = name ?? rank.Title, BaseJob = rank.BaseJob,
                Permissions = permissions ?? rank.Permissions,
            };

        public WGCompanyRequest Add(string name, int parent) =>
            new(WGCompanyAction.UpsertRank) { CompanyId = Id, ParentId = parent, Name = name, BaseJob = "Contractor" };

        /// <summary>Adds a rank as the owner and returns it.</summary>
        public async Task<WGCompanyRank> AddRank(string name, int parent)
        {
            await Request(Owner, Add(name, parent));
            return (await Ranks())[name];
        }

        /// <summary>Gives a member a rank as the owner.</summary>
        public async Task SetRank(string name, int rank)
        {
            await Ranks();
            await Request(Owner, new(WGCompanyAction.SetMemberRank) { CompanyId = Id, Target = Member(name).Profile, RankId = rank });
            await Ranks();
            Assert.That(Member(name).Rank, Is.EqualTo(rank));
        }

        public WGCompanyMember Member(string name) => Own.Members.Single(member => member.Name == name);

        /// <summary>Fetches the company and returns its ranks by title.</summary>
        public async Task<Dictionary<string, WGCompanyRank>> Ranks()
        {
            await Request(Owner, new(WGCompanyAction.Refresh));
            await pair.RunTicksSync(5);
            Dictionary<string, WGCompanyRank> result = null;
            await pair.Client.WaitPost(() => result = _client.State?.Own?.Ranks.ToDictionary(rank => rank.Title));
            Assert.That(result, Is.Not.Null);
            return result;
        }

        public async Task Request(ICommonSession player, WGCompanyRequest request)
        {
            await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
            await Run(() => Companies.HandleRequest(request, player));
            await Run(() => Companies.Flush());
        }

        /// <summary>Server tasks continue on the server thread, so they only finish while ticks run.</summary>
        public async Task Run(Func<Task> start)
        {
            Task task = null;
            await pair.Server.WaitPost(() => task = start());
            for (var i = 0; i < 600 && !task.IsCompleted; i++)
            {
                await pair.RunTicksSync(1);
                await Task.Delay(5);
            }
            Assert.That(task.IsCompleted, Is.True, "Server task timed out.");
            await task;
        }

        private async Task WaitFor(Func<bool> condition)
        {
            var done = false;
            for (var i = 0; i < 600 && !done; i++)
            {
                await pair.Server.WaitPost(() => done = condition());
                if (!done)
                {
                    await pair.RunTicksSync(1);
                    await Task.Delay(10);
                }
            }
            Assert.That(done, Is.True);
        }
    }
}
