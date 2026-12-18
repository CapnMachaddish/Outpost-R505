#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Explosion.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    private static readonly MobGrenadeRules GrenadeRules = new(4.5f, 9f, 8f, 3f, 3f, 20f, 1.5f);

    /// <summary>Makes the crewman know of the hostile where it stands, noticed five seconds ago and not seen since.</summary>
    private void NoticedEarlier(EntityUid member, EntityUid hostile)
    {
        if (!SEntMan.EntityExists(hostile))
            return;

        var now = STiming.CurTime;
        var senses = SEntMan.GetComponent<MobSensesComponent>(member);
        Server.System<MobSensesSystem>().Recall((member, senses), hostile,
            SEntMan.GetComponent<TransformComponent>(hostile).Coordinates, now, now);
        Server.System<MobSensesSystem>().GetKnown(member, hostile)!.NoticedAt = now - TimeSpan.FromSeconds(5);
    }

    /// <summary>The skill table's tiers and tactics, and a crewman's offset clamped to Green..Elite.</summary>
    [Test]
    public async Task SkillTableAndOffsetsClamp()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGCrewSkills.Of(WGCrewSkill.Green).DamageTaken, Is.EqualTo(1.3f));
            Assert.That(WGCrewSkills.Of(WGCrewSkill.Regular).DamageTaken, Is.EqualTo(1.15f));
            Assert.That(WGCrewSkills.Of(WGCrewSkill.Veteran).DamageTaken, Is.EqualTo(1f));
            Assert.That(WGCrewSkills.Of(WGCrewSkill.Elite).DamageTaken, Is.EqualTo(1f));

            // Grenades are each level's MobGrenade trait values.
            Assert.That(SkillTrait<MobOverwatchComponent>(WGCrewSkill.Green).Enabled
                || SkillTrait<MobGrenadeComponent>(WGCrewSkill.Green).Enabled
                || SkillTrait<MobItemUseComponent>(WGCrewSkill.Green).Treats, Is.False,
                "Greens fight as before.");
            var regular = SkillTrait<MobGrenadeComponent>(WGCrewSkill.Regular);
            Assert.That(SkillTrait<MobOverwatchComponent>(WGCrewSkill.Regular).Enabled && regular.Enabled, Is.True);
            Assert.That(regular.CookTime, Is.Zero);
            Assert.That(SkillTrait<MobSquadComponent>(WGCrewSkill.Regular).Hunters, Is.EqualTo(1));
            var veteran = SkillTrait<MobGrenadeComponent>(WGCrewSkill.Veteran);
            Assert.That(SkillTrait<MobItemUseComponent>(WGCrewSkill.Veteran).Treats, Is.True);
            Assert.That(SkillTrait<MobSquadComponent>(WGCrewSkill.Veteran).Hunters, Is.EqualTo(2));
            Assert.That(SkillTrait<MobSquadComponent>(WGCrewSkill.Green).Rallies, Is.False);
            Assert.That(SkillTrait<MobSquadComponent>(WGCrewSkill.Regular).Rallies && SkillTrait<MobSquadComponent>(WGCrewSkill.Veteran).Rallies
                && SkillTrait<MobSquadComponent>(WGCrewSkill.Elite).Rallies, Is.True);
            Assert.That(SkillTrait<MobGrenadeComponent>(WGCrewSkill.Elite).CookTime, Is.GreaterThan(veteran.CookTime));

            var crew = new WGCrewComponent { Skill = WGCrewSkill.Green, SkillOffset = -1 };
            Assert.That(WGCrewSkills.Effective(crew), Is.EqualTo(WGCrewSkill.Green));
            crew.Skill = WGCrewSkill.Elite;
            crew.SkillOffset = 2;
            Assert.That(WGCrewSkills.Effective(crew), Is.EqualTo(WGCrewSkill.Elite));
            crew.Skill = WGCrewSkill.Regular;
            crew.SkillOffset = 1;
            Assert.That(WGCrewSkills.Effective(crew), Is.EqualTo(WGCrewSkill.Veteran));
            Assert.That(WGCrewSkills.Of(crew), Is.EqualTo(WGCrewSkills.Of(WGCrewSkill.Veteran)));
        });
        await Task.CompletedTask;
    }

    /// <summary>
    /// With the hunt not his to take, a regular crewman covers a known hostile behind a wall with his weapon drawn,
    /// and holsters once he no longer knows of it; a green crewman does not brace at all.
    /// </summary>
    [Test]
    public async Task RegularCrewBraceAndGreensDoNot()
    {
        var hands = Server.System<SharedHandsSystem>();
        var deck = await CreateDeck(new Vector2(6, 0), 11, gravity: true);
        EntityUid regular = default, green = default, hostile = default;
        await Server.WaitAssertion(() =>
        {
            for (var x = 0; x < 11; x++)
                SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(x + 0.5f, 4.5f)));
            hostile = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(5.5f, 8.5f)));
            regular = ConvoyCrew(deck, "WGCrewDeckhand", "brace", new Vector2(2.5f, 1.5f));
            green = ConvoyCrew(deck, "WGCrewDeckhand", "brace", new Vector2(7.5f, 1.5f));
            var heard = STiming.CurTime + TimeSpan.FromSeconds(600);
            foreach (var (member, skill) in new[] { (regular, WGCrewSkill.Regular), (green, WGCrewSkill.Green) })
            {
                var crew = SEntMan.GetComponent<WGCrewComponent>(member);
                SetSkill(member, skill);
                // He may not go after it himself, so knowing of it can only make him brace.
                crew.Pursues = false;
                Server.System<MobSensesSystem>().Report(member, hostile, keepUntil: heard);
                SEntMan.GetComponent<HTNComponent>(member).Enabled = true;
            }

            var weapons = Server.System<WGCrewWeaponSystem>();
            Assert.That(weapons.CanSee(regular, hostile), Is.False, "Precondition: the wall hides the hostile.");
            Assert.That(weapons.Assess(regular, hostile), Is.EqualTo(WGCrewEngage.Brace));
            Assert.That(weapons.Assess(green, hostile), Is.EqualTo(WGCrewEngage.No));
        });

        await WaitUntil(() => hands.TryGetActiveItem(regular, out var held) && SEntMan.HasComponent<GunComponent>(held.Value)
                && Server.System<MobOverwatchSystem>().Covering(regular) == hostile,
            300, () => $"A regular should draw and brace for a hostile he knows of. {Describe(regular)}");
        await RunTicks(60);
        await Server.WaitAssertion(() =>
        {
            Assert.That(hands.TryGetActiveItem(green, out _), Is.False, $"A green should not brace. {Describe(green)}");
            Assert.That(hands.TryGetActiveItem(regular, out var held) && SEntMan.HasComponent<GunComponent>(held.Value), Is.True,
                "The brace holds while he knows of the hostile.");
            Server.System<MobSensesSystem>().Forget(regular, hostile);
        });

        await WaitUntil(() => !hands.TryGetActiveItem(regular, out _), 600,
            () => $"He should holster once he no longer knows of the hostile. {Describe(regular)}");
    }

    /// <summary>
    /// A crewman throws a grenade round the corner a known hostile holds: it lands within the blast of the hostile,
    /// an elite's cook leaves at least the minimum fuse, a green never throws, nobody throws with a crewmate in the
    /// blast or inside the crew's cooldown, and an interrupted thrower lets the armed grenade go.
    /// </summary>
    [Test]
    public async Task CrewThrowGrenadesRoundACorner()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 13, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var grenades = Server.System<MobGrenadeSystem>();
            var weapons = Server.System<WGCrewWeaponSystem>();
            var inventory = Server.System<InventorySystem>();
            var hands = Server.System<SharedHandsSystem>();
            var xform = Server.System<SharedTransformSystem>();

            // A wall between the thrower's corner and the hostile, open at its left end.
            for (var x = 5; x < 13; x++)
                SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(x + 0.5f, 4.5f)));
            var hostile = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(8.5f, 6.5f)));
            var thrower = new Vector2(1.5f, 1.5f);

            EntityUid Thrower(WGCrewSkill skill, Vector2? at = null)
            {
                var member = ConvoyCrew(deck, "WGCrewDeckhand", "frag", at ?? thrower);
                var crew = SEntMan.GetComponent<WGCrewComponent>(member);
                SetSkill(member, skill);
                Server.System<MobSensesSystem>().Report(member, hostile, keepUntil: STiming.CurTime + TimeSpan.FromSeconds(60));
                NoticedEarlier(member, hostile);
                // Replace the air tank and leave the pistol in the second pocket.
                inventory.TryUnequip(member, "pocket1", silent: true, force: true);
                var grenade = SEntMan.SpawnAtPosition("ExGrenade", new EntityCoordinates(deck, at ?? thrower));
                Assert.That(inventory.TryEquip(member, grenade, "pocket1", silent: true, force: true), Is.True);
                return member;
            }

            var green = Thrower(WGCrewSkill.Green);
            Assert.That(grenades.TryPlan(green, GrenadeRules, out _, out _, out _, hostile), Is.False, "Greens never throw.");
            SEntMan.DeleteEntity(green);

            var careful = Thrower(WGCrewSkill.Regular);
            Assert.That(weapons.CanSee(careful, hostile), Is.False, "Precondition: the wall hides the hostile.");
            var mate = ConvoyCrew(deck, "WGCrewDeckhand", "frag", new Vector2(6.5f, 6.5f));
            Assert.That(grenades.TryPlan(careful, GrenadeRules, out _, out _, out _, hostile), Is.False,
                "Never with a crewmate in the blast.");
            SEntMan.DeleteEntity(careful);

            // Once that crewmate is down beside the hostile he holds no throw back. A fresh thrower: a refused plan waits to retry.
            Server.System<MobStateSystem>().ChangeMobState(mate, MobState.Critical);
            var steady = Thrower(WGCrewSkill.Regular);
            Assert.That(grenades.TryPlan(steady, GrenadeRules, out _, out _, out _, hostile), Is.True,
                $"A fallen crewmate must not shield the hostile from grenades. {Describe(steady)}");
            SEntMan.DeleteEntity(mate);
            SEntMan.DeleteEntity(steady);

            var elite = Thrower(WGCrewSkill.Elite);
            Assert.That(grenades.TryPlan(elite, GrenadeRules, out var grenade, out var target, out var at, hostile), Is.True,
                $"An elite should find somewhere to throw. {Describe(elite)}");
            Assert.That(target.Uid, Is.EqualTo(hostile));
            var landing = xform.ToMapCoordinates(at).Position;
            var there = xform.GetWorldPosition(hostile);
            Assert.That(Vector2.Distance(landing, there), Is.LessThanOrEqualTo(GrenadeRules.LandNear));
            Assert.That(Vector2.Distance(landing, there), Is.LessThan(GrenadeRules.BlastRadius));
            Assert.That(Vector2.Distance(landing, xform.GetWorldPosition(elite)), Is.GreaterThan(GrenadeRules.BlastRadius));

            Assert.That(grenades.Ready(elite, grenade, target.Uid, at, GrenadeRules, target.Position), Is.True);
            var armed = SEntMan.GetComponent<MobArmedGrenadeComponent>(elite);
            Assert.That(hands.IsHolding(elite, grenade, out _), Is.True, "The grenade is in his hand.");
            Assert.That(SEntMan.HasComponent<ActiveTimerTriggerComponent>(grenade), Is.True, "It is armed.");
            Assert.That(grenades.BlastHeld(hostile), Is.True, "Nobody hunts into the blast.");
            var fuse = SEntMan.GetComponent<OnUseTimerTriggerComponent>(grenade).Delay;
            var cook = (float) (armed.ThrowTime - STiming.CurTime).TotalSeconds;
            var flight = Vector2.Distance(landing, xform.GetWorldPosition(elite)) / 11f;
            Assert.That(cook, Is.GreaterThan(0f), "An elite cooks it.");
            Assert.That(fuse - cook - flight, Is.GreaterThanOrEqualTo(GrenadeRules.MinFuse - 0.01f),
                "The minimum fuse is left when it lands.");

            grenades.Release(elite);
            Assert.That(SEntMan.HasComponent<MobArmedGrenadeComponent>(elite), Is.False);
            Assert.That(hands.IsHolding(elite, grenade, out _), Is.False, "An interrupted thrower never keeps an armed grenade.");

            // A fresh hostile where the first stood, with no grenade on its way, so only the cooldown can refuse it.
            SEntMan.DeleteEntity(hostile);
            SEntMan.DeleteEntity(elite);
            var fresh = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(8.5f, 6.5f)));
            void Knows(EntityUid member)
            {
                Server.System<MobSensesSystem>().Report(member, fresh, keepUntil: STiming.CurTime + TimeSpan.FromSeconds(60));
                NoticedEarlier(member, fresh);
            }

            var next = Thrower(WGCrewSkill.Elite);
            Knows(next);
            Assert.That(grenades.BlastHeld(fresh), Is.False, "Precondition: nothing is thrown at the fresh hostile.");
            Assert.That(grenades.TryPlan(next, GrenadeRules, out _, out _, out _, fresh), Is.False,
                "The crew waits out its cooldown.");

            // Another crew, outside that cooldown, can throw at the same hostile from just behind him.
            var behind = new Vector2(1.5f, 2.5f);
            var outsider = ConvoyCrew(deck, "WGCrewDeckhand", "other", behind);
            SetSkill(outsider, WGCrewSkill.Elite);
            Knows(outsider);
            inventory.TryUnequip(outsider, "pocket1", silent: true, force: true);
            Assert.That(inventory.TryEquip(outsider, SEntMan.SpawnAtPosition("ExGrenade", new EntityCoordinates(deck, behind)),
                "pocket1", silent: true, force: true), Is.True);
            Assert.That(grenades.TryPlan(outsider, GrenadeRules, out _, out _, out _, fresh), Is.True,
                $"Control: without the cooldown the throw is on. {Describe(outsider)}");
        });
    }

    /// <summary>
    /// Two crewmen who planned together throw only one grenade, and a crewmate who steps into the blast during the
    /// cook is never thrown at.
    /// </summary>
    [Test]
    public async Task GrenadeChecksAgainBeforeItLeavesTheHand()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 13, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var grenades = Server.System<MobGrenadeSystem>();
            var inventory = Server.System<InventorySystem>();
            var hands = Server.System<SharedHandsSystem>();
            var xform = Server.System<SharedTransformSystem>();

            for (var x = 5; x < 13; x++)
                SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(x + 0.5f, 4.5f)));
            var hostile = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(8.5f, 6.5f)));

            EntityUid Thrower(Vector2 at)
            {
                var member = ConvoyCrew(deck, "WGCrewDeckhand", "twin", at);
                var crew = SEntMan.GetComponent<WGCrewComponent>(member);
                SetSkill(member, WGCrewSkill.Elite);
                Server.System<MobSensesSystem>().Report(member, hostile, keepUntil: STiming.CurTime + TimeSpan.FromSeconds(60));
                NoticedEarlier(member, hostile);
                // Replace the air tank and leave the pistol in the second pocket.
                inventory.TryUnequip(member, "pocket1", silent: true, force: true);
                var grenade = SEntMan.SpawnAtPosition("ExGrenade", new EntityCoordinates(deck, at));
                Assert.That(inventory.TryEquip(member, grenade, "pocket1", silent: true, force: true), Is.True);
                return member;
            }

            var first = Thrower(new Vector2(1.5f, 1.5f));
            // Off to one side, so his throw does not pass over the first.
            var second = Thrower(new Vector2(2.5f, 0.5f));
            Assert.That(grenades.TryPlan(first, GrenadeRules, out var grenade, out var target, out var at, hostile), Is.True,
                $"The first should find somewhere to throw. {Describe(first)}");
            Assert.That(grenades.TryPlan(second, GrenadeRules, out var other, out var otherTarget, out var otherAt, hostile), Is.True,
                "Planned in the same moment, the second sees no cooldown yet.");
            Assert.That(grenades.Ready(first, grenade, target.Uid, at, GrenadeRules, target.Position), Is.True);
            Assert.That(grenades.Ready(second, other, otherTarget.Uid, otherAt, GrenadeRules, otherTarget.Position), Is.False,
                "The second must not arm inside the cooldown the first just started.");
            Assert.That(hands.IsHolding(second, other, out _), Is.False);

            // A crewmate steps up beside the hostile while the grenade cooks: every spot that reaches it is now in
            // the crewmate's blast, and the fuse has time to spare, so he keeps hold.
            var mate = ConvoyCrew(deck, "WGCrewDeckhand", "twin", new Vector2(9.5f, 6.5f));
            grenades.Release(first);
            Assert.That(SEntMan.HasComponent<MobArmedGrenadeComponent>(first), Is.True,
                "A grenade must not be thrown with a crewmate in its blast while the fuse can wait.");
            Assert.That(hands.IsHolding(first, grenade, out _), Is.True, "Held back, it stays in his hand.");

            // The crewmate moves off and the throw goes.
            SEntMan.DeleteEntity(mate);
            grenades.Release(first);
            Assert.That(SEntMan.HasComponent<MobArmedGrenadeComponent>(first), Is.False);
            Assert.That(hands.IsHolding(first, grenade, out _), Is.False, "Once the way is clear he throws.");

            SEntMan.DeleteEntity(grenade);
        });
    }

    /// <summary>A reaver hand stands a tier below his crew and an officer a tier above; a settings round trip keeps both.</summary>
    [Test]
    public async Task ReaverSkillOffsetsSurviveASettingsRoundTrip()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 7, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var setup = Server.System<WGCrewSetupSystem>();
            var posts = new List<WGCrewSetupPost>
            {
                new() { Position = new Vector2(1.5f), Loadout = "WGCrewPirateHand" },
                new() { Position = new Vector2(3.5f), Loadout = "WGCrewPirateOfficer" },
                new() { Position = new Vector2(5.5f), Loadout = "WGCrewPirateRifle" },
            };
            var mission = new WGCrewMission { Profile = "WGCrewProfilePirate", Group = "reavers", Skill = WGCrewSkill.Regular };
            Assert.That(setup.TrySpawn(deck, posts, mission, false, out var spawned), Is.True);
            foreach (var mob in spawned)
                SEntMan.GetComponent<HTNComponent>(mob).Enabled = false;

            WGCrewSkill Effective(EntityUid mob) => WGCrewSkills.Effective(SEntMan.GetComponent<WGCrewComponent>(mob));
            Assert.That(Effective(spawned[0]), Is.EqualTo(WGCrewSkill.Green));
            Assert.That(Effective(spawned[1]), Is.EqualTo(WGCrewSkill.Veteran));
            Assert.That(Effective(spawned[2]), Is.EqualTo(WGCrewSkill.Regular));
            Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(spawned[2], "pocket2", out var pocket)
                && SEntMan.HasComponent<OnUseTimerTriggerComponent>(pocket.Value), Is.True, "Reaver riflemen carry a grenade.");

            // Crew Setup reads back the crew's own skill and applies it again.
            var reread = new WGCrewMission
            {
                Profile = "WGCrewProfilePirate",
                Group = "reavers",
                Skill = SEntMan.GetComponent<WGCrewComponent>(spawned[0]).Skill,
            };
            Assert.That(setup.TryApplyMission(deck, reread), Is.True);
            Assert.That(Effective(spawned[0]), Is.EqualTo(WGCrewSkill.Green));
            Assert.That(Effective(spawned[1]), Is.EqualTo(WGCrewSkill.Veteran));
            Assert.That(Effective(spawned[2]), Is.EqualTo(WGCrewSkill.Regular));
        });
    }

    /// <summary>A rifleman with his rifle wielded frees a hand and readies his grenade, and gets his grip back after.</summary>
    [Test]
    public async Task WieldingRiflemanReadiesHisGrenade()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 11, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var posts = new List<WGCrewSetupPost> { new() { Position = new Vector2(1.5f), Loadout = "WGCrewPirateRifle" } };
            var mission = new WGCrewMission { Profile = "WGCrewProfilePirate", Group = "wielding", Skill = WGCrewSkill.Regular };
            Assert.That(Server.System<WGCrewSetupSystem>().TrySpawn(deck, posts, mission, false, out var spawned), Is.True);
            var rifleman = spawned[0];
            SEntMan.GetComponent<HTNComponent>(rifleman).Enabled = false;
            var weapons = Server.System<Content.Server._WG.Numob.MobInventorySystem>();
            var hands = Server.System<SharedHandsSystem>();
            Assert.That(weapons.TryDraw(rifleman), Is.True);
            var rifle = SEntMan.GetComponent<MobInventoryComponent>(rifleman).Drawn!.Value;
            Assert.That(SEntMan.GetComponent<WieldableComponent>(rifle).Wielded, Is.True, "Precondition: the rifle is wielded.");
            Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(rifleman, "pocket2", out var grenade), Is.True);

            var hostile = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(8.5f, 1.5f)));
            var at = new EntityCoordinates(deck, new Vector2(8.5f, 1.5f));
            Assert.That(Server.System<MobGrenadeSystem>().Ready(rifleman, grenade!.Value, hostile, at, GrenadeRules), Is.True,
                "Wielding never keeps him from taking the grenade in hand.");
            Assert.That(hands.IsHolding(rifleman, grenade.Value, out _), Is.True);
            Assert.That(hands.IsHolding(rifleman, rifle, out _), Is.True, "He keeps the rifle in his other hand.");

            Server.System<MobGrenadeSystem>().Release(rifleman);
            Assert.That(SEntMan.GetComponent<WieldableComponent>(rifle).Wielded, Is.True, "He takes his grip again.");
            SEntMan.DeleteEntity(grenade.Value);
        });
    }
}
