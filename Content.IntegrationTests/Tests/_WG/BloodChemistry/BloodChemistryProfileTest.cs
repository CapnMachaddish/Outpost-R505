using System.Linq;
using Content.Server.Database;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BloodChemistry;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.BloodChemistry;

/// <summary>
/// The profile keeps, copies and saves a blood chemistry pick, and validation drops one the species, biotype or traits
/// rule out.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBloodChemistryRules))]
public sealed class BloodChemistryProfileTest
{
    private static readonly ProtoId<WGBloodChemistryPrototype> Haemocyanin = "WGBloodChemistryHaemocyanin";
    private static readonly ProtoId<WGBloodChemistryPrototype> Haemoglobin = "WGBloodChemistryHaemoglobin";
    private static readonly ProtoId<WGBloodChemistryPrototype> Ammonoglobin = "WGBloodChemistryAmmonoglobin";
    private static readonly ProtoId<TraitPrototype> Hemophagia = "WGHemophagia";

    [Test]
    public async Task ProfileTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var db = GetDb(server);
        var user = new NetUserId(Guid.NewGuid());
        HumanoidCharacterProfile picked = default!;

        await server.WaitAssertion(() =>
        {
            var proto = server.ResolveDependency<IPrototypeManager>();

            HumanoidCharacterProfile Valid(HumanoidCharacterProfile profile)
            {
                return (HumanoidCharacterProfile) profile.Validated(pair.Player!, IoCManager.Instance!);
            }

            var human = HumanoidCharacterProfile.RandomWithSpecies("Human");
            picked = Valid(human.WithBloodChemistry(Haemocyanin));
            var hemophage = human.WithTraitPreference(Hemophagia, proto);

            Assert.Multiple(() =>
            {
                Assert.That(human.BloodChemistry, Is.Null, "Random profiles should keep the species' blood.");
                Assert.That(picked.BloodChemistry, Is.EqualTo(Haemocyanin), "A valid pick was dropped.");
                Assert.That(picked.Clone().BloodChemistry, Is.EqualTo(Haemocyanin), "Copies drop the pick.");
                Assert.That(picked.MemberwiseEquals(picked.Clone()), Is.True);
                Assert.That(picked.Clone().GetHashCode(), Is.EqualTo(picked.GetHashCode()));
                Assert.That(picked.MemberwiseEquals(picked.WithBloodChemistry(null)), Is.False);
                Assert.That(picked.Equals(picked.WithBloodChemistry(Haemoglobin)), Is.False);

                // Not a static field: the YAML linter checks static prototype ids.
                var unknown = new ProtoId<WGBloodChemistryPrototype>("WGBloodChemistryDoesNotExist");
                Assert.That(Valid(human.WithBloodChemistry(unknown)).BloodChemistry, Is.Null,
                    "An unknown chemistry should be dropped.");
                Assert.That(Valid(human.WithBloodChemistry(Ammonoglobin)).BloodChemistry, Is.Null,
                    "A chemistry that isn't pickable should be dropped.");
                Assert.That(Valid(HumanoidCharacterProfile.RandomWithSpecies("Avali").WithBloodChemistry(Haemoglobin))
                        .BloodChemistry, Is.Null,
                    "A chemistry blacklisting the species should be dropped.");
                Assert.That(Valid(HumanoidCharacterProfile.RandomWithSpecies("SlimePerson").WithBloodChemistry(Haemocyanin))
                        .BloodChemistry, Is.Null,
                    "A species with a locked chemistry can't pick another.");
                Assert.That(Valid(human.WithBiotype(WGBiotype.Synthetic).WithBloodChemistry(Haemocyanin))
                        .BloodChemistry, Is.Null,
                    "A synthetic body has no blood chemistry to pick.");

                Assert.That(hemophage.TraitPreferences, Does.Contain(Hemophagia), "The hemophage trait was not taken.");
                var validHemophage = Valid(hemophage.WithBloodChemistry(Haemocyanin));
                Assert.That(validHemophage.TraitPreferences, Does.Contain(Hemophagia), "The hemophage trait was dropped.");
                Assert.That(validHemophage.BloodChemistry, Is.Null,
                    "A trait that needs the species' own blood should drop the pick.");

                Assert.That(WGBloodChemistryRules.FromStored(WGBloodChemistryRules.ToStored(Haemocyanin)),
                    Is.EqualTo(Haemocyanin));
                Assert.That(WGBloodChemistryRules.ToStored(null), Is.Null);
                Assert.That(WGBloodChemistryRules.FromStored(""), Is.Null);
            });
        });

        await db.InitPrefsAsync(user, picked);
        var prefs = await db.GetPlayerPreferencesAsync(user);
        var loaded = (HumanoidCharacterProfile) prefs!.Characters.Single().Value;
        Assert.That(loaded.BloodChemistry, Is.EqualTo(Haemocyanin), "The pick was not saved.");

        await pair.CleanReturnAsync();
    }

    private static ServerDbSqlite GetDb(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var opsLog = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        builder.UseSqlite(conn);
        return new ServerDbSqlite(() => builder.Options, true, cfg, true, opsLog);
    }
}
