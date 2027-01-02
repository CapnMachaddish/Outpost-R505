#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Microsoft.EntityFrameworkCore;

namespace Content.IntegrationTests.Tests._WG.Persistence;

/// <summary>
/// Every table, and every column of a character or an account, is either put back by a round rollback or left alone on
/// purpose. When this fails, read Docs/_WG/Persistence/README.md before adding a name here.
/// </summary>
[TestFixture]
public sealed class RollbackCoverageTest
{
    /// <summary>Tables the panel's round snapshot keeps and a rollback puts back.</summary>
    private static readonly string[] RolledBack =
    {
        "profile_component", "profile_item", "wayfarer_safety_deposit_box", "wayfarer_safety_deposit_box_item",
        "wolfgate_bank_ledger", "wolfgate_character_faction", "wolfgate_company", "wolfgate_company_ledger",
        "wolfgate_company_licence", "wolfgate_company_member", "wolfgate_company_rank", "wolfgate_contract_standing",
        "wolfgate_contract_story", "wolfgate_crossing", "wolfgate_shard", "wolfgate_side_mail", "wolfgate_side_total", "wolfgate_side_wallet",
    };

    /// <summary>Tables a rollback doesn't touch, by reason.</summary>
    private static readonly string[] LeftAlone =
    {
        // Staff records, bans, logs and server settings.
        "admin", "admin_flag", "admin_log", "admin_log_player", "admin_messages", "admin_notes", "admin_rank",
        "admin_rank_flag", "admin_watchlists", "assigned_user_id", "ban_template", "blacklist", "connection_log",
        "ipintel_cache", "play_time", "player", "player_round", "role_whitelists", "round", "server", "server_ban",
        "server_ban_exemption", "server_ban_hit", "server_role_ban", "server_role_unban", "server_unban",
        "uploaded_resource_log", "whitelist", "wolfgate_admin_observer", "wolfgate_ahelp_message",
        "wolfgate_ahelp_ticket", "wolfgate_body_rig_sharing_ban", "wolfgate_company_notice",
        "wolfgate_player_position",

        // What staff changed about a server's settings, and who did.
        "wolfgate_dial", "wolfgate_dial_change",

        // Which servers share the database and who holds each account. Out of date the moment a server stops.
        "wolfgate_account_lease", "wolfgate_side_server",

        // Counts of what weapons did in fights. No row belongs to a player or says who fought.
        "wolfgate_balance_fight",

        // Chosen in the character editor or the options, and worth nothing.
        "antag", "company_members", "consent_freetext_read_receipt", "consent_settings", "consent_toggle", "job",
        "profile_loadout", "profile_loadout_group", "profile_role_loadout", "trait", "wolfgate_nano_chat_number",
        "wolfgate_ship_command_preset",

        // Whom players hid from their own ghost. Only staff undo one, so a rollback must not.
        "wolfgate_ghost_hide",

        // What players made or wrote. Losing it would be worse than keeping it.
        "wolfgate_body_rig", "wolfgate_body_rig_entry", "wolfgate_chronicle_entry", "wolfgate_custom_marking",
        "wolfgate_custom_marking_art", "wolfgate_painting", "wolfgate_photo", "wolfgate_photo_album",
        "wolfgate_powder_creation", "wolfgate_powder_like",

        // Feedback, guidebook, mentors, applications and scores.
        "wolfgate_census", "wolfgate_census_response", "wolfgate_company_application", "wolfgate_feedback_report",
        "wolfgate_game_score", "wolfgate_guidebook_page_stat", "wolfgate_guidebook_player",
        "wolfgate_guidebook_rating", "wolfgate_guidebook_report", "wolfgate_guidebook_revision",
        "wolfgate_guidebook_search_miss", "wolfgate_guidebook_visit", "wolfgate_mentor",
        "wolfgate_mentor_application", "wolfgate_mentor_canned", "wolfgate_mentor_ticket",
        "wolfgate_mentor_ticket_message",
    };

    /// <summary>Tables with columns of both sorts: the columns that are put back, and the ones left alone.</summary>
    private static readonly Dictionary<string, (string[] RolledBack, string[] LeftAlone)> Mixed = new()
    {
        ["profile"] = (new[]
        {
            // Bioaugments, black goo and ichor are entries in augments. Learned programs are entries in flags.
            "bank_balance", "augments", "augment_unlocks", "flags",
        }, new[]
        {
            // Who the character is, how they look and sound. Free to change in the editor.
            "profile_id", "slot", "preference_id", "char_name", "flavor_text", "age", "sex", "gender", "species",
            "markings", "hair_name", "hair_color", "facial_hair_name", "facial_hair_color", "eye_color",
            "skin_color", "height", "width", "spawn_priority", "pref_unavailable", "company", "custom_species_name",
            "genitals", "scream_voice", "laugh_voice", "headshot_url", "mismatched_parts", "custom_markings",
            "body_rig", "body_rig_underwear", "hidden_underwear", "marking_glow", "cyborg_description", "leg_stance",
            "biotype", "blood_color", "blood_chemistry", "chat_font", "voice_color", "combat_music",
            "typing_indicator", "message_sound", "speech_voice", "innate_organs", "walking_sound",
        }),
        ["preference"] = (new[] { "mono_coins" }, new[] { "preference_id", "user_id", "selected_character_slot", "admin_ooc_color" }),
    };

    private const string Help = "See Docs/_WG/Persistence/README.md: a rollback has to put it back, or there has to be a reason not to.";

    /// <summary>
    /// Everything a rollback puts back is of value, so a side server (_WG/SideServer) either refuses to write it or it is
    /// money it may write. Fails for a new table or column of value until somebody decided which.
    /// </summary>
    [Test]
    public void ASideServerKnowsWhatItMayNotWrite()
    {
        var value = RolledBack.Concat(Mixed.SelectMany(table => table.Value.RolledBack.Select(column => $"{table.Key}.{column}")));
        var decided = WGSideWriteGuard.Refused
            .Concat(WGSideWriteGuard.RefusedColumns.SelectMany(table => table.Value.Select(column => $"{table.Key}.{column}")))
            .Concat(WGSideWriteGuard.Allowed)
            .ToList();
        Assert.Multiple(() =>
        {
            Assert.That(decided, Is.EquivalentTo(value), "WGSideWriteGuard has to list it under Refused or RefusedColumns, or under Allowed with a reason.");
            Assert.That(decided, Is.Unique);
        });
    }

    [Test]
    public void EverythingKeptBetweenRoundsIsAccountedFor()
    {
        // Only the model is read, so the database is never opened.
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite("Data Source=:memory:").Options;
        using var context = new SqliteServerDbContext(options);
        var tables = context.Model.GetEntityTypes()
            .Where(type => type.GetTableName() != null)
            .GroupBy(type => type.GetTableName()!)
            .ToDictionary(group => group.Key, group => group.SelectMany(type => type.GetProperties()).Select(property => property.GetColumnName()).ToHashSet());

        var listed = RolledBack.Concat(LeftAlone).Concat(Mixed.Keys).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(tables.Keys.Except(listed), Is.Empty, $"New tables. {Help}");
            Assert.That(listed.Except(tables.Keys), Is.Empty, "Listed here, but no longer in the database.");
            Assert.That(listed, Is.Unique, "A table is listed twice.");
            foreach (var (table, (back, left)) in Mixed)
            {
                var columns = back.Concat(left).ToList();
                Assert.That(tables[table].Except(columns), Is.Empty, $"New columns in {table}. {Help}");
                Assert.That(columns.Except(tables[table]), Is.Empty, $"Listed for {table}, but no longer there.");
                Assert.That(columns, Is.Unique, $"A column of {table} is listed twice.");
            }
        });
    }
}