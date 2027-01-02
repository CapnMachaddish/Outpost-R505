using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net;
using System.Text.Json;
using Content.Shared.Database;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace Content.Server.Database
{
    public abstract class ServerDbContext : DbContext
    {
        protected ServerDbContext(DbContextOptions options) : base(options)
        {
        }

        public DbSet<Preference> Preference { get; set; } = null!;
        public DbSet<Profile> Profile { get; set; } = null!;
        // WOLFGATE(Genitals) START: consent system ported from HardLight
        public DbSet<ConsentSettings> ConsentSettings { get; set; } = null!;
        public DbSet<ConsentFreetextReadReceipt> ConsentFreetextReadReceipt { get; set; } = null!;
        // WOLFGATE END
        public DbSet<AssignedUserId> AssignedUserId { get; set; } = null!;
        public DbSet<Player> Player { get; set; } = default!;
        public DbSet<Admin> Admin { get; set; } = null!;
        public DbSet<AdminRank> AdminRank { get; set; } = null!;
        public DbSet<Round> Round { get; set; } = null!;
        public DbSet<Server> Server { get; set; } = null!;
        public DbSet<AdminLog> AdminLog { get; set; } = null!;
        public DbSet<AdminLogPlayer> AdminLogPlayer { get; set; } = null!;
        public DbSet<Whitelist> Whitelist { get; set; } = null!;
        public DbSet<Blacklist> Blacklist { get; set; } = null!;
        public DbSet<ServerBan> Ban { get; set; } = default!;
        public DbSet<ServerUnban> Unban { get; set; } = default!;
        public DbSet<ServerBanExemption> BanExemption { get; set; } = default!;
        public DbSet<ConnectionLog> ConnectionLog { get; set; } = default!;
        public DbSet<ServerBanHit> ServerBanHit { get; set; } = default!;
        public DbSet<ServerRoleBan> RoleBan { get; set; } = default!;
        public DbSet<ServerRoleUnban> RoleUnban { get; set; } = default!;
        public DbSet<PlayTime> PlayTime { get; set; } = default!;
        public DbSet<UploadedResourceLog> UploadedResourceLog { get; set; } = default!;
        public DbSet<AdminNote> AdminNotes { get; set; } = null!;
        public DbSet<AdminWatchlist> AdminWatchlists { get; set; } = null!;
        public DbSet<AdminMessage> AdminMessages { get; set; } = null!;
        public DbSet<RoleWhitelist> RoleWhitelists { get; set; } = null!;
        public DbSet<BanTemplate> BanTemplate { get; set; } = null!;
        public DbSet<IPIntelCache> IPIntelCache { get; set; } = null!;
        public DbSet<CompanyMember> CompanyMembers { get; set; } = null!;
        public DbSet<WayfarerSafetyDepositBox> WayfarerSafetyDepositBox { get; set; } = null!;
        public DbSet<WayfarerSafetyDepositBoxItem> WayfarerSafetyDepositBoxItem { get; set; } = null!;
        // WOLFGATE(CustomMarkings) START: player-drawn marking art and each player's library of it
        public DbSet<WolfgateCustomMarkingArt> WolfgateCustomMarkingArt { get; set; } = null!;
        public DbSet<WolfgateCustomMarking> WolfgateCustomMarking { get; set; } = null!;
        // WOLFGATE END
        // WOLFGATE(BodyRig) START: player-made bodies and each player's library of them
        public DbSet<WolfgateBodyRig> WolfgateBodyRig { get; set; } = null!;
        public DbSet<WolfgateBodyRigEntry> WolfgateBodyRigEntry { get; set; } = null!;
        public DbSet<WolfgateBodyRigSharingBan> WolfgateBodyRigSharingBan { get; set; } = null!;
        // WOLFGATE END
        public DbSet<WolfgateFeedbackReport> WolfgateFeedbackReport { get; set; } = null!; // WOLFGATE(Feedback): player bug reports and suggestions
        // WOLFGATE(Companies) START: player-run companies, their ranks, members and ledger
        public DbSet<WolfgateCompany> WolfgateCompany { get; set; } = null!;
        public DbSet<WolfgateCompanyRank> WolfgateCompanyRank { get; set; } = null!;
        public DbSet<WolfgateCompanyMember> WolfgateCompanyMember { get; set; } = null!;
        public DbSet<WolfgateCompanyLedger> WolfgateCompanyLedger { get; set; } = null!;
        public DbSet<WolfgateCompanyLicence> WolfgateCompanyLicence { get; set; } = null!;
        public DbSet<WolfgateCompanyApplication> WolfgateCompanyApplication { get; set; } = null!;
        public DbSet<WolfgateCompanyNotice> WolfgateCompanyNotice { get; set; } = null!;
        // WOLFGATE END

        public DbSet<WolfgateGameScore> WolfgateGameScore { get; set; } = null!; // WOLFGATE(GameHub): best level scores
        public DbSet<WolfgateGhostHide> WolfgateGhostHide { get; set; } = null!; // WOLFGATE(GhostHide): whom players hid from their own ghost
        public DbSet<WolfgateShard> WolfgateShard { get; set; } = null!; // WOLFGATE(Shards): zones that live on disk, and which file of each counts
        // WOLFGATE(Dials) START: what staff changed about a server's settings
        public DbSet<WolfgateDial> WolfgateDial { get; set; } = null!;
        public DbSet<WolfgateDialChange> WolfgateDialChange { get; set; } = null!;
        // WOLFGATE END
        public DbSet<WolfgateBalanceFight> WolfgateBalanceFight { get; set; } = null!; // WOLFGATE(BalanceStats): what each weapon did in each round
        public DbSet<WolfgateBankLedger> WolfgateBankLedger { get; set; } = null!; // WOLFGATE(BankLedger): each character's bank history
        // WOLFGATE(SideServer) START: two game servers on one database
        public DbSet<WolfgateSideServer> WolfgateSideServer { get; set; } = null!;
        public DbSet<WolfgateAccountLease> WolfgateAccountLease { get; set; } = null!;
        public DbSet<WolfgateCrossing> WolfgateCrossing { get; set; } = null!; // WOLFGATE(Crossing): people on their way between two servers
        public DbSet<WolfgateSideMail> WolfgateSideMail { get; set; } = null!;
        public DbSet<WolfgateSideTotal> WolfgateSideTotal { get; set; } = null!;
        public DbSet<WolfgateSideWallet> WolfgateSideWallet { get; set; } = null!;
        // WOLFGATE END
        public DbSet<WolfgateContractStanding> WolfgateContractStanding { get; set; } = null!; // WOLFGATE(Contracts): standing with contractors
        public DbSet<WolfgateContractStory> WolfgateContractStory { get; set; } = null!; // WOLFGATE(Contracts): how far each character is through each story
        public DbSet<WolfgatePhoto> WolfgatePhoto { get; set; } = null!; // WOLFGATE(Photography): photo images by hash
        public DbSet<WolfgatePhotoAlbum> WolfgatePhotoAlbum { get; set; } = null!; // WOLFGATE(Photography): albums
        // WOLFGATE(Census) START: censuses from the SSymphony panel and the answers to them
        public DbSet<WolfgateCensus> WolfgateCensus { get; set; } = null!;
        public DbSet<WolfgateCensusResponse> WolfgateCensusResponse { get; set; } = null!;
        // WOLFGATE END
        public DbSet<WolfgateShipCommandPreset> WolfgateShipCommandPreset { get; set; } = null!; // WOLFGATE(ShipCommand): players' ship presets
        public DbSet<WolfgateNanoChatNumber> WolfgateNanoChatNumber { get; set; } = null!; // WOLFGATE(NanoChat): each character's number
        public DbSet<WolfgatePainting> WolfgatePainting { get; set; } = null!; // WOLFGATE(Paintings): the art catalogue
        public DbSet<WolfgatePowderCreation> WolfgatePowderCreation { get; set; } = null!; // WOLFGATE(PowderToy): creations in the shared gallery
        public DbSet<WolfgatePowderLike> WolfgatePowderLike { get; set; } = null!; // WOLFGATE(PowderToy): each player's +1s
        public DbSet<WolfgateCharacterFaction> WolfgateCharacterFaction { get; set; } = null!; // WOLFGATE(FactionLock): per-character faction lock
        public DbSet<WolfgateChronicleEntry> WolfgateChronicleEntry { get; set; } = null!; // WOLFGATE(RaceSkrell): the pages of a Skrell's chronicle
        public DbSet<WolfgateAdminObserver> WolfgateAdminObserver { get; set; } = null!; // WOLFGATE(AdminObserver): admins' observer settings
        // WOLFGATE(Mentors) START: the mentor roster and applications to join it
        public DbSet<WolfgateMentor> WolfgateMentor { get; set; } = null!;
        public DbSet<WolfgateMentorApplication> WolfgateMentorApplication { get; set; } = null!;
        // WOLFGATE END
        // WOLFGATE(MentorHelp) START: Mentor Help tickets, their messages and the canned answers
        public DbSet<WolfgateMentorTicket> WolfgateMentorTicket { get; set; } = null!;
        public DbSet<WolfgateMentorTicketMessage> WolfgateMentorTicketMessage { get; set; } = null!;
        public DbSet<WolfgateMentorCanned> WolfgateMentorCanned { get; set; } = null!;
        // WOLFGATE END
        // WOLFGATE(AHelpTickets) START: ahelp tickets and their messages, kept for good
        public DbSet<WolfgateAhelpTicket> WolfgateAhelpTicket { get; set; } = null!;
        public DbSet<WolfgateAhelpMessage> WolfgateAhelpMessage { get; set; } = null!;
        // WOLFGATE END
        public DbSet<WolfgatePlayerPosition> WolfgatePlayerPosition { get; set; } = null!; // WOLFGATE(LogInvestigator): where players were, for "who was nearby"
        // WOLFGATE(Guidebook) START: players' guidebook settings, page totals, visits, ratings, page reports and suggested edits
        public DbSet<WolfgateGuidebookPlayer> WolfgateGuidebookPlayer { get; set; } = null!;
        public DbSet<WolfgateGuidebookPageStat> WolfgateGuidebookPageStat { get; set; } = null!;
        public DbSet<WolfgateGuidebookSearchMiss> WolfgateGuidebookSearchMiss { get; set; } = null!;
        public DbSet<WolfgateGuidebookRating> WolfgateGuidebookRating { get; set; } = null!;
        public DbSet<WolfgateGuidebookRevision> WolfgateGuidebookRevision { get; set; } = null!;
        public DbSet<WolfgateGuidebookVisit> WolfgateGuidebookVisit { get; set; } = null!;
        public DbSet<WolfgateGuidebookReport> WolfgateGuidebookReport { get; set; } = null!;
        // WOLFGATE END

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Preference>()
                .HasIndex(p => p.UserId)
                .IsUnique();

            modelBuilder.Entity<Profile>()
                .HasIndex(p => new {p.Slot, PrefsId = p.PreferenceId})
                .IsUnique();

            // WOLFGATE(Genitals) START: consent system ported from HardLight
            modelBuilder.Entity<ConsentSettings>()
                .HasIndex(c => new { c.UserId, c.ProfileId })
                .IsUnique();

            modelBuilder.Entity<ConsentSettings>()
                .HasOne(c => c.Profile)
                .WithOne(p => p.ConsentSettings)
                .HasForeignKey<ConsentSettings>(c => c.ProfileId)
                .IsRequired(false);

            modelBuilder.Entity<ConsentToggle>()
                .HasIndex(c => new { c.ConsentSettingsId, c.ToggleProtoId })
                .IsUnique();

            modelBuilder.Entity<ConsentToggle>()
                .HasOne(c => c.ConsentSettings)
                .WithMany(c => c.ConsentToggles)
                .HasForeignKey(c => c.ConsentSettingsId)
                .IsRequired();

            modelBuilder.Entity<ConsentFreetextReadReceipt>()
                .HasIndex(c => new { c.ReaderUserId, c.ReadConsentSettingsId })
                .IsUnique();

            modelBuilder.Entity<ConsentFreetextReadReceipt>()
                .HasOne(c => c.ReadConsentSettings)
                .WithMany(c => c.ReadReceipts)
                .HasForeignKey(c => c.ReadConsentSettingsId)
                .IsRequired();
            // WOLFGATE END

            // Mono start
            modelBuilder.Entity<ProfileComponent>()
                .HasOne(e => e.Profile)
                .WithMany(e => e.Components)
                .HasForeignKey(e => e.ProfileId)
                .IsRequired();

            modelBuilder.Entity<ProfileItem>()
                .HasOne(e => e.Profile)
                .WithMany(e => e.Items)
                .HasForeignKey(e => e.ProfileId)
                .IsRequired();
            // Mono end

            modelBuilder.Entity<Antag>()
                .HasIndex(p => new {HumanoidProfileId = p.ProfileId, p.AntagName})
                .IsUnique();

            modelBuilder.Entity<Trait>()
                .HasIndex(p => new {HumanoidProfileId = p.ProfileId, p.TraitName})
                .IsUnique();

            modelBuilder.Entity<ProfileRoleLoadout>()
                .HasOne(e => e.Profile)
                .WithMany(e => e.Loadouts)
                .HasForeignKey(e => e.ProfileId)
                .IsRequired();

            modelBuilder.Entity<ProfileLoadoutGroup>()
                .HasOne(e => e.ProfileRoleLoadout)
                .WithMany(e => e.Groups)
                .HasForeignKey(e => e.ProfileRoleLoadoutId)
                .IsRequired();

            modelBuilder.Entity<ProfileLoadout>()
                .HasOne(e => e.ProfileLoadoutGroup)
                .WithMany(e => e.Loadouts)
                .HasForeignKey(e => e.ProfileLoadoutGroupId)
                .IsRequired();

            modelBuilder.Entity<Job>()
                .HasIndex(j => j.ProfileId);

            modelBuilder.Entity<Job>()
                .HasIndex(j => j.ProfileId, "IX_job_one_high_priority")
                .IsUnique()
                .HasFilter("priority = 3");

            modelBuilder.Entity<Job>()
                .HasIndex(j => new { j.ProfileId, j.JobName })
                .IsUnique();

            modelBuilder.Entity<AssignedUserId>()
                .HasIndex(p => p.UserName)
                .IsUnique();

            // Can't have two usernames with the same user ID.
            modelBuilder.Entity<AssignedUserId>()
                .HasIndex(p => p.UserId)
                .IsUnique();

            modelBuilder.Entity<Admin>()
                .HasOne(p => p.AdminRank)
                .WithMany(p => p!.Admins)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AdminFlag>()
                .HasIndex(f => new {f.Flag, f.AdminId})
                .IsUnique();

            modelBuilder.Entity<AdminRankFlag>()
                .HasIndex(f => new {f.Flag, f.AdminRankId})
                .IsUnique();

            modelBuilder.Entity<AdminLog>()
                .HasKey(log => new {log.RoundId, log.Id});

            modelBuilder.Entity<AdminLog>()
                .Property(log => log.Id);

            modelBuilder.Entity<AdminLog>()
                .HasIndex(log => log.Date);

            modelBuilder.Entity<PlayTime>()
                .HasIndex(v => new { v.PlayerId, Role = v.Tracker })
                .IsUnique();

            modelBuilder.Entity<AdminLogPlayer>()
                .HasOne(player => player.Player)
                .WithMany(player => player.AdminLogs)
                .HasForeignKey(player => player.PlayerUserId)
                .HasPrincipalKey(player => player.UserId);

            // WOLFGATE(LogInvestigator) START: a player's logs are read newest first, and this index hands them over in that order
            // modelBuilder.Entity<AdminLogPlayer>()
            //     .HasIndex(p => p.PlayerUserId);
            modelBuilder.Entity<AdminLogPlayer>()
                .HasIndex(p => new { p.PlayerUserId, p.RoundId, p.LogId });
            // WOLFGATE END

            modelBuilder.Entity<Round>()
                .HasIndex(round => round.StartDate);

            modelBuilder.Entity<AdminLogPlayer>()
                .HasKey(logPlayer => new {logPlayer.RoundId, logPlayer.LogId, logPlayer.PlayerUserId});

            modelBuilder.Entity<ServerBan>()
                .HasIndex(p => p.PlayerUserId);

            modelBuilder.Entity<ServerBan>()
                .HasIndex(p => p.Address);

            modelBuilder.Entity<ServerBan>()
                .HasIndex(p => p.PlayerUserId);

            modelBuilder.Entity<ServerUnban>()
                .HasIndex(p => p.BanId)
                .IsUnique();

            modelBuilder.Entity<ServerBan>().ToTable(t =>
                t.HasCheckConstraint("HaveEitherAddressOrUserIdOrHWId", "address IS NOT NULL OR player_user_id IS NOT NULL OR hwid IS NOT NULL"));

            // Ban exemption can't have flags 0 since that wouldn't exempt anything.
            // The row should be removed if setting to 0.
            modelBuilder.Entity<ServerBanExemption>().ToTable(t =>
                t.HasCheckConstraint("FlagsNotZero", "flags != 0"));

            modelBuilder.Entity<ServerRoleBan>()
                .HasIndex(p => p.PlayerUserId);

            modelBuilder.Entity<ServerRoleBan>()
                .HasIndex(p => p.Address);

            modelBuilder.Entity<ServerRoleBan>()
                .HasIndex(p => p.PlayerUserId);

            modelBuilder.Entity<ServerRoleUnban>()
                .HasIndex(p => p.BanId)
                .IsUnique();

            modelBuilder.Entity<ServerRoleBan>().ToTable(t =>
                t.HasCheckConstraint("HaveEitherAddressOrUserIdOrHWId", "address IS NOT NULL OR player_user_id IS NOT NULL OR hwid IS NOT NULL"));

            modelBuilder.Entity<Player>()
                .HasIndex(p => p.UserId)
                .IsUnique();

            modelBuilder.Entity<Player>()
                .HasIndex(p => p.LastSeenUserName);

            modelBuilder.Entity<ConnectionLog>()
                .HasIndex(p => p.UserId);

            modelBuilder.Entity<ConnectionLog>()
                .HasIndex(p => p.Time);

            modelBuilder.Entity<ConnectionLog>()
                .Property(p => p.ServerId)
                .HasDefaultValue(0);

            modelBuilder.Entity<ConnectionLog>()
                .HasOne(p => p.Server)
                .WithMany(p => p.ConnectionLogs)
                .OnDelete(DeleteBehavior.SetNull);

            // SetNull is necessary for created by/edited by-s here,
            // so you can safely delete admins (GDPR right to erasure) while keeping the notes intact

            modelBuilder.Entity<AdminNote>()
                .HasOne(note => note.Player)
                .WithMany(player => player.AdminNotesReceived)
                .HasForeignKey(note => note.PlayerUserId)
                .HasPrincipalKey(player => player.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AdminNote>()
                .HasOne(version => version.CreatedBy)
                .WithMany(author => author.AdminNotesCreated)
                .HasForeignKey(note => note.CreatedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AdminNote>()
                .HasOne(version => version.LastEditedBy)
                .WithMany(author => author.AdminNotesLastEdited)
                .HasForeignKey(note => note.LastEditedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AdminNote>()
                .HasOne(version => version.DeletedBy)
                .WithMany(author => author.AdminNotesDeleted)
                .HasForeignKey(note => note.DeletedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AdminWatchlist>()
                .HasOne(note => note.Player)
                .WithMany(player => player.AdminWatchlistsReceived)
                .HasForeignKey(note => note.PlayerUserId)
                .HasPrincipalKey(player => player.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AdminWatchlist>()
                .HasOne(version => version.CreatedBy)
                .WithMany(author => author.AdminWatchlistsCreated)
                .HasForeignKey(note => note.CreatedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AdminWatchlist>()
                .HasOne(version => version.LastEditedBy)
                .WithMany(author => author.AdminWatchlistsLastEdited)
                .HasForeignKey(note => note.LastEditedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AdminWatchlist>()
                .HasOne(version => version.DeletedBy)
                .WithMany(author => author.AdminWatchlistsDeleted)
                .HasForeignKey(note => note.DeletedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AdminMessage>()
                .HasOne(note => note.Player)
                .WithMany(player => player.AdminMessagesReceived)
                .HasForeignKey(note => note.PlayerUserId)
                .HasPrincipalKey(player => player.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AdminMessage>()
                .HasOne(version => version.CreatedBy)
                .WithMany(author => author.AdminMessagesCreated)
                .HasForeignKey(note => note.CreatedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AdminMessage>()
                .HasOne(version => version.LastEditedBy)
                .WithMany(author => author.AdminMessagesLastEdited)
                .HasForeignKey(note => note.LastEditedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AdminMessage>()
                .HasOne(version => version.DeletedBy)
                .WithMany(author => author.AdminMessagesDeleted)
                .HasForeignKey(note => note.DeletedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            // A message cannot be "dismissed" without also being "seen".
            modelBuilder.Entity<AdminMessage>().ToTable(t =>
                t.HasCheckConstraint("NotDismissedAndSeen",
                    "NOT dismissed OR seen"));

            modelBuilder.Entity<ServerBan>()
                .HasOne(ban => ban.CreatedBy)
                .WithMany(author => author.AdminServerBansCreated)
                .HasForeignKey(ban => ban.BanningAdmin)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<ServerBan>()
                .HasOne(ban => ban.LastEditedBy)
                .WithMany(author => author.AdminServerBansLastEdited)
                .HasForeignKey(ban => ban.LastEditedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<ServerRoleBan>()
                .HasOne(ban => ban.CreatedBy)
                .WithMany(author => author.AdminServerRoleBansCreated)
                .HasForeignKey(ban => ban.BanningAdmin)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<ServerRoleBan>()
                .HasOne(ban => ban.LastEditedBy)
                .WithMany(author => author.AdminServerRoleBansLastEdited)
                .HasForeignKey(ban => ban.LastEditedById)
                .HasPrincipalKey(author => author.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<RoleWhitelist>()
                .HasOne(w => w.Player)
                .WithMany(p => p.JobWhitelists)
                .HasForeignKey(w => w.PlayerUserId)
                .HasPrincipalKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // Changes for modern HWID integration
            modelBuilder.Entity<Player>()
                .OwnsOne(p => p.LastSeenHWId)
                .Property(p => p.Hwid)
                .HasColumnName("last_seen_hwid");

            modelBuilder.Entity<Player>()
                .OwnsOne(p => p.LastSeenHWId)
                .Property(p => p.Type)
                .HasDefaultValue(HwidType.Legacy);

            modelBuilder.Entity<ServerBan>()
                .OwnsOne(p => p.HWId)
                .Property(p => p.Hwid)
                .HasColumnName("hwid");

            modelBuilder.Entity<ServerBan>()
                .OwnsOne(p => p.HWId)
                .Property(p => p.Type)
                .HasDefaultValue(HwidType.Legacy);

            modelBuilder.Entity<ServerRoleBan>()
                .OwnsOne(p => p.HWId)
                .Property(p => p.Hwid)
                .HasColumnName("hwid");

            modelBuilder.Entity<ServerRoleBan>()
                .OwnsOne(p => p.HWId)
                .Property(p => p.Type)
                .HasDefaultValue(HwidType.Legacy);

            modelBuilder.Entity<ConnectionLog>()
                .OwnsOne(p => p.HWId)
                .Property(p => p.Hwid)
                .HasColumnName("hwid");

            modelBuilder.Entity<ConnectionLog>()
                .OwnsOne(p => p.HWId)
                .Property(p => p.Type)
                .HasDefaultValue(HwidType.Legacy);

            // Mono
            modelBuilder.Entity<CompanyMember>()
                .HasOne(w => w.Player)
                .WithMany(p => p.CompanyMembers)
                .HasForeignKey(w => w.PlayerUserId)
                .HasPrincipalKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // Wayfarer Safety Deposit Box configuration
            modelBuilder.Entity<WayfarerSafetyDepositBox>()
                .HasIndex(b => b.BoxId)
                .IsUnique();

            modelBuilder.Entity<WayfarerSafetyDepositBox>()
                .HasIndex(b => b.OwnerUserId);

            modelBuilder.Entity<WayfarerSafetyDepositBoxItem>()
                .HasOne(i => i.Box)
                .WithMany(b => b.Items)
                .HasForeignKey(i => i.BoxId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WayfarerSafetyDepositBoxItem>()
                .HasIndex(i => i.BoxId);

            // WOLFGATE(CustomMarkings) START: a library entry points at its art, which outlives it
            modelBuilder.Entity<WolfgateCustomMarking>()
                .HasIndex(m => m.PlayerUserId);

            modelBuilder.Entity<WolfgateCustomMarking>()
                .HasOne(m => m.Art)
                .WithMany()
                .HasForeignKey(m => m.ArtHash)
                .HasConstraintName("FK_wolfgate_custom_marking_art")
                .OnDelete(DeleteBehavior.Restrict);

            // Counted by who saved it and when, to cap how much new art one player stores in a day.
            modelBuilder.Entity<WolfgateCustomMarkingArt>()
                .HasIndex(a => new { a.UploaderUserId, a.UploadedAt });

            // Art saved before canvases had a size is all 32.
            modelBuilder.Entity<WolfgateCustomMarkingArt>()
                .Property(a => a.Canvas)
                .HasDefaultValue(32);
            // WOLFGATE END

            // WOLFGATE(BodyRig) START: a library entry points at its body, which outlives it
            modelBuilder.Entity<WolfgateBodyRigEntry>()
                .HasIndex(e => e.PlayerUserId);

            modelBuilder.Entity<WolfgateBodyRigEntry>()
                .HasOne(e => e.Body)
                .WithMany()
                .HasForeignKey(e => e.BodyHash)
                .HasConstraintName("FK_wolfgate_body_rig_entry_body")
                .OnDelete(DeleteBehavior.Restrict);

            // Counted by who saved it and when, to cap how many new bodies one player stores in a day.
            modelBuilder.Entity<WolfgateBodyRig>()
                .HasIndex(b => new { b.UploaderUserId, b.UploadedAt });

            // What players share is listed newest first.
            modelBuilder.Entity<WolfgateBodyRigEntry>()
                .HasIndex(e => new { e.Part, e.PublishedAt });

            // Looked up by body, to tell which ones a saved character still has.
            modelBuilder.Entity<Profile>()
                .HasIndex(p => p.BodyRig);
            // WOLFGATE END

            // WOLFGATE(Feedback) START: counted by who sent it and when for the daily limit, and listed by status
            modelBuilder.Entity<WolfgateFeedbackReport>()
                .HasIndex(r => new { r.PlayerUserId, r.CreatedAt });

            modelBuilder.Entity<WolfgateFeedbackReport>()
                .HasIndex(r => r.Status);
            // WOLFGATE END

            // WOLFGATE(GameHub) START: one best score per player, game and level
            modelBuilder.Entity<WolfgateGameScore>()
                .HasIndex(s => new { s.PlayerUserId, s.Game, s.Level })
                .IsUnique();

            modelBuilder.Entity<WolfgateGameScore>()
                .HasIndex(s => s.Game);
            // WOLFGATE END

            // WOLFGATE(Contracts) START: one standing per character and contractor
            modelBuilder.Entity<WolfgateContractStanding>()
                .HasIndex(s => new { s.PlayerUserId, s.CharacterName, s.Contractor })
                .IsUnique();
            // WOLFGATE END

            // WOLFGATE(Contracts) START: one place in each story per character
            modelBuilder.Entity<WolfgateContractStory>()
                .HasIndex(s => new { s.PlayerUserId, s.CharacterName, s.Story })
                .IsUnique();
            // WOLFGATE END

            // WOLFGATE(Companies) START: names and tags are unique; a character's membership goes with the character
            modelBuilder.Entity<WolfgateCompany>()
                .HasIndex(c => c.Name)
                .IsUnique();

            modelBuilder.Entity<WolfgateCompany>()
                .HasIndex(c => c.Tag)
                .IsUnique();

            modelBuilder.Entity<WolfgateCompanyRank>()
                .HasOne(r => r.Company)
                .WithMany(c => c.Ranks)
                .HasForeignKey(r => r.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateCompanyRank>()
                .HasOne(r => r.ParentRank)
                .WithMany()
                .HasForeignKey(r => r.ParentRankId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<WolfgateCompanyMember>()
                .HasOne(m => m.Company)
                .WithMany(c => c.Members)
                .HasForeignKey(m => m.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateCompanyMember>()
                .HasOne(m => m.Profile)
                .WithOne()
                .HasForeignKey<WolfgateCompanyMember>(m => m.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateCompanyLedger>()
                .HasOne(l => l.Company)
                .WithMany()
                .HasForeignKey(l => l.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateCompanyLedger>()
                .HasIndex(l => new { l.CompanyId, l.Time });

            modelBuilder.Entity<WolfgateCompanyLicence>()
                .HasOne(l => l.Company)
                .WithMany()
                .HasForeignKey(l => l.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateCompanyApplication>()
                .HasOne(a => a.Company)
                .WithMany()
                .HasForeignKey(a => a.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateCompanyApplication>()
                .HasOne(a => a.Profile)
                .WithMany()
                .HasForeignKey(a => a.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateCompanyApplication>()
                .HasIndex(a => new { a.CompanyId, a.ProfileId })
                .IsUnique();

            modelBuilder.Entity<WolfgateCompanyNotice>()
                .HasOne(n => n.Company)
                .WithMany()
                .HasForeignKey(n => n.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);
            // WOLFGATE END

            // WOLFGATE(Shards) START: a server reads all of its own zones when it starts
            modelBuilder.Entity<WolfgateShard>()
                .HasIndex(s => s.ServerId);
            // WOLFGATE END

            // WOLFGATE(Crossing) START: looked up for each player who joins
            modelBuilder.Entity<WolfgateCrossing>()
                .HasIndex(c => c.UserId);
            // WOLFGATE END

            // WOLFGATE(Dials) START: one value for each dial of a server, and its history by server
            modelBuilder.Entity<WolfgateDial>()
                .HasIndex(d => new { d.ServerId, d.Dial })
                .IsUnique();

            modelBuilder.Entity<WolfgateDialChange>()
                .HasIndex(c => new { c.ServerId, c.Dial });
            // WOLFGATE END

            // WOLFGATE(GhostHide) START: a player hides another once
            modelBuilder.Entity<WolfgateGhostHide>()
                .HasIndex(h => new { h.PlayerUserId, h.HiddenUserId })
                .IsUnique();
            // WOLFGATE END

            // WOLFGATE(BalanceStats) START: read and rewritten by round, pruned by day
            modelBuilder.Entity<WolfgateBalanceFight>()
                .HasIndex(f => f.RoundId);

            modelBuilder.Entity<WolfgateBalanceFight>()
                .HasIndex(f => f.Day);
            // WOLFGATE END

            // WOLFGATE(BankLedger) START: a character's bank history goes with the character, newest first
            modelBuilder.Entity<WolfgateBankLedger>()
                .HasOne(l => l.Profile)
                .WithMany()
                .HasForeignKey(l => l.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateBankLedger>()
                .HasIndex(l => new { l.ProfileId, l.Time });
            // WOLFGATE END

            // WOLFGATE(SideServer) START: money on its way, wallets and shares go with their character
            modelBuilder.Entity<WolfgateSideMail>()
                .HasOne(m => m.Profile)
                .WithMany()
                .HasForeignKey(m => m.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateSideTotal>()
                .HasOne(t => t.Profile)
                .WithMany()
                .HasForeignKey(t => t.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateSideWallet>()
                .HasOne(w => w.Profile)
                .WithMany()
                .HasForeignKey(w => w.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);
            // WOLFGATE END

            // WOLFGATE(RaceSkrell) START: a character's chronicle goes with the character, one page a round
            modelBuilder.Entity<WolfgateChronicleEntry>()
                .HasOne(e => e.Profile)
                .WithMany()
                .HasForeignKey(e => e.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateChronicleEntry>()
                .HasIndex(e => new { e.ProfileId, e.RoundId })
                .IsUnique();
            // WOLFGATE END

            // WOLFGATE(PowderToy) START: each creation once, and one +1 from a player, which goes with the creation
            modelBuilder.Entity<WolfgatePowderCreation>()
                .HasIndex(c => c.Hash)
                .IsUnique();

            modelBuilder.Entity<WolfgatePowderLike>()
                .HasKey(l => new { l.CreationId, l.UserId });

            modelBuilder.Entity<WolfgatePowderLike>()
                .HasOne(l => l.Creation)
                .WithMany(c => c.Likes)
                .HasForeignKey(l => l.CreationId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgatePowderLike>()
                .HasIndex(l => l.UserId);
            // WOLFGATE END

            // WOLFGATE(FactionLock) START: a character's faction lock goes with the character
            modelBuilder.Entity<WolfgateCharacterFaction>()
                .HasOne(f => f.Profile)
                .WithOne()
                .HasForeignKey<WolfgateCharacterFaction>(f => f.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);
            // WOLFGATE END

            // WOLFGATE(Photography) START: a saved album belongs to a character
            modelBuilder.Entity<WolfgatePhotoAlbum>()
                .HasOne(a => a.Profile)
                .WithMany()
                .HasForeignKey(a => a.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgatePhotoAlbum>()
                .HasIndex(a => a.ProfileId);
            // WOLFGATE END

            // WOLFGATE(Census) START: one answer per player and census, gone with the census
            modelBuilder.Entity<WolfgateCensus>()
                .Property(c => c.Description)
                .HasDefaultValue("");

            modelBuilder.Entity<WolfgateCensus>()
                .Property(c => c.CreatedBy)
                .HasDefaultValue("");

            modelBuilder.Entity<WolfgateCensus>()
                .Property(c => c.Anonymous)
                .HasDefaultValue(false);

            modelBuilder.Entity<WolfgateCensusResponse>()
                .HasOne(r => r.Census)
                .WithMany(c => c.Responses)
                .HasForeignKey(r => r.CensusId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateCensusResponse>()
                .HasIndex(r => new { r.CensusId, r.PlayerUserId })
                .IsUnique();

            modelBuilder.Entity<WolfgateCensusResponse>()
                .HasIndex(r => r.CensusId);
            // WOLFGATE END

            // WOLFGATE(ShipCommand) START: one preset per player, vessel design and name
            modelBuilder.Entity<WolfgateShipCommandPreset>()
                .HasIndex(p => new { p.PlayerUserId, p.Vessel, p.Name })
                .IsUnique();
            // WOLFGATE END

            // WOLFGATE(NanoChat) START: a number belongs to one character, gone with it
            modelBuilder.Entity<WolfgateNanoChatNumber>()
                .HasOne(n => n.Profile)
                .WithMany()
                .HasForeignKey(n => n.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateNanoChatNumber>()
                .HasIndex(n => n.Number)
                .IsUnique();
            // WOLFGATE END

            // WOLFGATE(AdminObserver) START: one observer document per admin
            modelBuilder.Entity<WolfgateAdminObserver>()
                .HasIndex(o => o.PlayerUserId)
                .IsUnique();
            // WOLFGATE END

            // WOLFGATE(Mentors) START: defaults for rows the panel writes, applications listed by player
            modelBuilder.Entity<WolfgateMentor>()
                .Property(m => m.History)
                .HasDefaultValue("[]");

            modelBuilder.Entity<WolfgateMentor>()
                .Property(m => m.StaffNotes)
                .HasDefaultValue("");

            modelBuilder.Entity<WolfgateMentorApplication>()
                .HasIndex(a => a.UserId);
            // WOLFGATE END

            // WOLFGATE(MentorHelp) START: messages gone with their ticket, tickets searched by player, mentor and date
            modelBuilder.Entity<WolfgateMentorTicketMessage>()
                .HasOne(m => m.Ticket)
                .WithMany(t => t.Messages)
                .HasForeignKey(m => m.TicketId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateMentorTicketMessage>()
                .HasIndex(m => m.SenderUserId);

            modelBuilder.Entity<WolfgateMentorTicket>()
                .HasIndex(t => t.PlayerUserId);

            modelBuilder.Entity<WolfgateMentorTicket>()
                .HasIndex(t => t.ClaimedBy);

            modelBuilder.Entity<WolfgateMentorTicket>()
                .HasIndex(t => t.OpenedAt);
            // WOLFGATE END

            // WOLFGATE(AHelpTickets) START: tickets are listed by player and round; messages go with their ticket
            modelBuilder.Entity<WolfgateAhelpTicket>()
                .HasIndex(t => new { t.PlayerUserId, t.OpenedAt });

            modelBuilder.Entity<WolfgateAhelpTicket>()
                .HasIndex(t => t.RoundId);

            modelBuilder.Entity<WolfgateAhelpMessage>()
                .HasOne(m => m.Ticket)
                .WithMany(t => t.Messages)
                .HasForeignKey(m => m.TicketId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WolfgateAhelpMessage>()
                .HasIndex(m => new { m.TicketId, m.SentAt });
            // WOLFGATE END

            // WOLFGATE(LogInvestigator) START: position samples are read by round and time
            modelBuilder.Entity<WolfgatePlayerPosition>()
                .HasIndex(p => new { p.RoundId, p.SampledAt });
            // WOLFGATE END

            // WOLFGATE(Guidebook) START: one row per player, per day and page, per day and term, and per player and page; visit and report lookups
            modelBuilder.Entity<WolfgateGuidebookPlayer>()
                .HasIndex(p => p.PlayerUserId)
                .IsUnique();

            modelBuilder.Entity<WolfgateGuidebookPageStat>()
                .HasIndex(s => new { s.Day, s.Page })
                .IsUnique();

            modelBuilder.Entity<WolfgateGuidebookSearchMiss>()
                .HasIndex(m => new { m.Day, m.Term })
                .IsUnique();

            modelBuilder.Entity<WolfgateGuidebookRating>()
                .HasIndex(r => new { r.PlayerUserId, r.Page })
                .IsUnique();

            modelBuilder.Entity<WolfgateGuidebookRating>()
                .HasIndex(r => r.Page);

            // Edits are listed by status and page, and counted by author and time for the daily limit.
            modelBuilder.Entity<WolfgateGuidebookRevision>()
                .HasIndex(r => r.Status);

            modelBuilder.Entity<WolfgateGuidebookRevision>()
                .HasIndex(r => r.Page);

            modelBuilder.Entity<WolfgateGuidebookRevision>()
                .HasIndex(r => new { r.AuthorUserId, r.Created });

            // Visits are listed by player and by page, and pruned by age.
            modelBuilder.Entity<WolfgateGuidebookVisit>()
                .HasIndex(v => v.PlayerUserId);

            modelBuilder.Entity<WolfgateGuidebookVisit>()
                .HasIndex(v => v.Page);

            modelBuilder.Entity<WolfgateGuidebookVisit>()
                .HasIndex(v => v.Opened);

            // Reports are listed by status and age and by page, and counted by player and time for the daily limit.
            modelBuilder.Entity<WolfgateGuidebookReport>()
                .HasIndex(r => new { r.Status, r.Created });

            modelBuilder.Entity<WolfgateGuidebookReport>()
                .HasIndex(r => r.Page);

            modelBuilder.Entity<WolfgateGuidebookReport>()
                .HasIndex(r => new { r.PlayerUserId, r.Created });
            // WOLFGATE END
        }

        public virtual IQueryable<AdminLog> SearchLogs(IQueryable<AdminLog> query, string searchText)
        {
            return query.Where(log => EF.Functions.Like(log.Message, "%" + searchText + "%"));
        }

        public abstract int CountAdminLogs();
    }

    public class Preference
    {
        // NOTE: on postgres there SHOULD be an FK ensuring that the selected character slot always exists.
        // I had to use a migration to implement it and as a result its creation is a finicky mess.
        // Because if I let EFCore know about it it would explode on a circular reference.
        // Also it has to be DEFERRABLE INITIALLY DEFERRED so that insertion of new preferences works.
        // Also I couldn't figure out how to create it on SQLite.
        public int Id { get; set; }
        public Guid UserId { get; set; }
        public int SelectedCharacterSlot { get; set; }
        public string AdminOOCColor { get; set; } = null!;
        public long MonoCoins { get; set; } = 0;
        public List<Profile> Profiles { get; } = new();
    }

    public class Profile
    {
        public int Id { get; set; }
        public int Slot { get; set; }
        [Column("char_name")] public string CharacterName { get; set; } = null!;
        public string FlavorText { get; set; } = null!;
        public int Age { get; set; }
        public int BankBalance { get; set; }
        public string Sex { get; set; } = null!;
        public string Gender { get; set; } = null!;
        public string Species { get; set; } = null!;
        [Column(TypeName = "jsonb")] public JsonDocument? Markings { get; set; } = null!;
        public string HairName { get; set; } = null!;
        public string HairColor { get; set; } = null!;
        public string FacialHairName { get; set; } = null!;
        public string FacialHairColor { get; set; } = null!;
        public string EyeColor { get; set; } = null!;
        public string SkinColor { get; set; } = null!;
        public float Height { get; set; } = 1.0f;
        public float Width { get; set; } = 1.0f;
        public int SpawnPriority { get; set; } = 0;
        public List<Job> Jobs { get; } = new();
        public List<Antag> Antags { get; } = new();
        public List<Trait> Traits { get; } = new();

        public List<ProfileRoleLoadout> Loadouts { get; } = new();

        [Column("pref_unavailable")] public DbPreferenceUnavailableMode PreferenceUnavailable { get; set; }

        public string Company { get; set; } = "None";

        // WOLFGATE(Humanoid): player-set species name override, empty when unused.
        [Column("custom_species_name")] public string CustomSpeciesName { get; set; } = "";

        // WOLFGATE(Genitals): creator anatomy as versioned JSON; empty until the profile is migrated or saved.
        [Column("genitals")] public string Genitals { get; set; } = "";

        // WOLFGATE(EmoteVoices) START: scream and laugh chosen in the creator; empty keeps the species' own.
        [Column("scream_voice")] public string ScreamVoice { get; set; } = "";
        [Column("laugh_voice")] public string LaughVoice { get; set; } = "";
        // WOLFGATE END

        // Mono start
        public string[] Flags { get; set; } = [];
        public List<ProfileComponent> Components { get; } = [];
        public List<ProfileItem> Items { get; } = [];
        // Mono end

        // WOLFGATE(Headshot): image URL shown on examine, empty when unused.
        [Column("headshot_url")] public string HeadshotUrl { get; set; } = "";

        // WOLFGATE(Species): saves the Mismatched parts option (every species' markings, hair and facial hair)
        [Column("mismatched_parts")] public bool MismatchedParts { get; set; }

        // WOLFGATE(CustomMarkings): the custom markings worn, as hash:placement pairs; empty for none.
        [Column("custom_markings")] public string CustomMarkings { get; set; } = "";

        // WOLFGATE(BodyRig): hash of the character's custom body; empty for the species' own.
        [Column("body_rig"), MaxLength(64)] public string BodyRig { get; set; } = "";

        // WOLFGATE(BodyRig): whether underwear markings are drawn over the custom body.
        [Column("body_rig_underwear")] public bool BodyRigUnderwear { get; set; }

        // WOLFGATE(Underwear): the slots hidden when the character loads
        [Column("hidden_underwear")] public int HiddenUnderwear { get; set; }

        // WOLFGATE(MarkingGlow): the markings, eyes and hair made to glow, ;-separated; empty for none.
        [Column("marking_glow")] public string MarkingGlow { get; set; } = "";

        // WOLFGATE(Cyborgs): what examining the character shows while they play a cyborg; empty for none.
        [Column("cyborg_description")] public string CyborgDescription { get; set; } = "";

        // WOLFGATE(LegStyle): the legs picked in the creator, 0 for the species' own.
        [Column("leg_stance")] public int LegStance { get; set; }

        // WOLFGATE(Biotype): organic or synthetic body, 0 for the species' own.
        [Column("biotype")] public int Biotype { get; set; }

        // WOLFGATE(Augments) START: augments picked per slot (slot:augment[:style] entries) and priced ones paid for.
        [Column("augments")] public string Augments { get; set; } = "";
        [Column("augment_unlocks")] public string AugmentUnlocks { get; set; } = "";
        // WOLFGATE END

        // WOLFGATE(InnateOrgans): the organs picked, as versioned JSON; empty for none.
        [Column("innate_organs")] public string InnateOrgans { get; set; } = "";

        // WOLFGATE(BloodColour): blood and flesh colour as hex, null for the species' own.
        [Column("blood_color")] public string? BloodColor { get; set; }

        // WOLFGATE(BloodChemistry): the wgBloodChemistry prototype id, null for the species' own.
        [Column("blood_chemistry")] public string? BloodChemistry { get; set; }

        // WOLFGATE(ChatFont): the wgChatFont prototype id, empty for the default.
        [Column("chat_font")] public string ChatFont { get; set; } = "";

        // WOLFGATE(WalkingSound): the wgWalkingSound prototype id, empty for the default.
        [Column("walking_sound")] public string WalkingSound { get; set; } = "";

        // WOLFGATE(ChatFormatting): the colours of the character's speech, hex with commas between, empty for none.
        [Column("voice_color")] public string VoiceColor { get; set; } = "";

        // WOLFGATE(CombatMusic): the combat playlist, comma-separated wgCombatTrack ids, empty for the faction's own.
        [Column("combat_music")] public string CombatMusic { get; set; } = "";

        // WOLFGATE(TypingBubble): the typingIndicator prototype id, null for the species' own.
        [Column("typing_indicator")] public string? TypingIndicator { get; set; }

        // WOLFGATE(EmoteVoices): the wgMessageSound prototype id, empty for the species' own.
        [Column("message_sound")] public string MessageSound { get; set; } = "";

        // WOLFGATE(Voice): the voice settings as JSON, null in rows saved before voices existed.
        [Column("speech_voice")] public string? SpeechVoice { get; set; }

        public int PreferenceId { get; set; }
        public Preference Preference { get; set; } = null!;

        public ConsentSettings? ConsentSettings { get; set; } // WOLFGATE(Genitals): consent system
    }

    // WOLFGATE(Genitals) START: consent system ported from HardLight
    #region Consent Settings

    public class ConsentSettings
    {
        [Key]
        public int Id { get; set; }

        [ForeignKey("Player")]
        public Guid UserId { get; set; }

        // If this is non-null it means these settings are specific to that character rather than global.
        [ForeignKey("Profile")]
        public int? ProfileId { get; set; }

        [Required]
        public string ConsentFreetext { get; set; } = null!;

        [Required]
        public DateTime ConsentFreetextUpdatedAt { get; set; }

        // Relations
        public List<ConsentToggle> ConsentToggles { get; set; } = null!;
        public List<ConsentFreetextReadReceipt> ReadReceipts { get; set; } = null!;
        public Profile? Profile { get; set; }
    }

    public class ConsentToggle
    {
        [Key]
        public int Id { get; set; }

        [ForeignKey("ConsentSettings")]
        public int ConsentSettingsId { get; set; }

        [Required]
        public string ToggleProtoId { get; set; } = null!;

        [Required]
        public string ToggleProtoState { get; set; } = null!;

        // Relations
        public ConsentSettings ConsentSettings { get; set; } = null!;
    }

    public class ConsentFreetextReadReceipt
    {
        public int Id { get; set; }

        public int ReadConsentSettingsId { get; set; }
        public Guid ReaderUserId { get; set; }

        public DateTime ReadAt { get; set; }

        // Relations
        public ConsentSettings ReadConsentSettings { get; set; } = null!;
    }

    #endregion
    // WOLFGATE END

    // Mono start
    public class ProfileComponent
    {
        public int Id { get; set; }
        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;
        public string Data { get; set; } = null!;
        public bool Sticky { get; set; }
    }

    public class ProfileItem
    {
        public int Id { get; set; }
        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;
        public string Data { get; set; } = null!;
        public bool Sticky { get; set; }
    }
    // Mono end

    public class Job
    {
        public int Id { get; set; }
        public Profile Profile { get; set; } = null!;
        public int ProfileId { get; set; }

        public string JobName { get; set; } = null!;
        public DbJobPriority Priority { get; set; }
    }

    public enum DbJobPriority
    {
        // These enum values HAVE to match the ones in JobPriority in Content.Shared
        Never = 0,
        Low = 1,
        Medium = 2,
        High = 3
    }

    public class Antag
    {
        public int Id { get; set; }
        public Profile Profile { get; set; } = null!;
        public int ProfileId { get; set; }

        public string AntagName { get; set; } = null!;
    }

    public class Trait
    {
        public int Id { get; set; }
        public Profile Profile { get; set; } = null!;
        public int ProfileId { get; set; }

        public string TraitName { get; set; } = null!;
    }

    #region Loadouts

    /// <summary>
    /// Corresponds to a single role's loadout inside the DB.
    /// </summary>
    public class ProfileRoleLoadout
    {
        public int Id { get; set; }

        public int ProfileId { get; set; }

        public Profile Profile { get; set; } = null!;

        /// <summary>
        /// The corresponding role prototype on the profile.
        /// </summary>
        public string RoleName { get; set; } = string.Empty;

        /// <summary>
        /// Custom name of the role loadout if it supports it.
        /// </summary>
        [MaxLength(256)]
        public string? EntityName { get; set; }

        // WOLFGATE(Roles) START: custom job title
        /// <summary>
        /// Player-written job title, for roles that allow one.
        /// </summary>
        [MaxLength(256)]
        public string? CustomJobTitle { get; set; }
        // WOLFGATE END

        /// <summary>
        /// Store the saved loadout groups. These may get validated and removed when loaded at runtime.
        /// </summary>
        public List<ProfileLoadoutGroup> Groups { get; set; } = new();
    }

    /// <summary>
    /// Corresponds to a loadout group prototype with the specified loadouts attached.
    /// </summary>
    public class ProfileLoadoutGroup
    {
        public int Id { get; set; }

        public int ProfileRoleLoadoutId { get; set; }

        /// <summary>
        /// The corresponding RoleLoadout that owns this.
        /// </summary>
        public ProfileRoleLoadout ProfileRoleLoadout { get; set; } = null!;

        /// <summary>
        /// The corresponding group prototype.
        /// </summary>
        public string GroupName { get; set; } = string.Empty;

        /// <summary>
        /// Selected loadout prototype. Null if none is set.
        /// May get validated at runtime and updated to to the default.
        /// </summary>
        public List<ProfileLoadout> Loadouts { get; set; } = new();
    }

    /// <summary>
    /// Corresponds to a selected loadout.
    /// </summary>
    public class ProfileLoadout
    {
        public int Id { get; set; }

        public int ProfileLoadoutGroupId { get; set; }

        public ProfileLoadoutGroup ProfileLoadoutGroup { get; set; } = null!;

        /// <summary>
        /// Corresponding loadout prototype.
        /// </summary>
        public string LoadoutName { get; set; } = string.Empty;

        // WOLFGATE(Gags): colours picked for the loadout's recolourable item, comma-separated hex; empty for its own.
        // WOLFGATE(CustomItems): also holds the item's custom name and description, as entries a colour reader skips.
        public string GagsColors { get; set; } = string.Empty;

        /*
         * Insert extra data here like custom descriptions or colors or whatever.
         */
    }

    #endregion

    public enum DbPreferenceUnavailableMode
    {
        // These enum values HAVE to match the ones in PreferenceUnavailableMode in Shared.
        StayInLobby = 0,
        SpawnAsOverflow,
    }

    public class AssignedUserId
    {
        public int Id { get; set; }
        public string UserName { get; set; } = null!;

        public Guid UserId { get; set; }
    }

    [Table("player")]
    public class Player
    {
        public int Id { get; set; }

        // Permanent data
        public Guid UserId { get; set; }
        public DateTime FirstSeenTime { get; set; }

        // Data that gets updated on each join.
        public string LastSeenUserName { get; set; } = null!;
        public DateTime LastSeenTime { get; set; }
        public IPAddress LastSeenAddress { get; set; } = null!;
        public TypedHwid? LastSeenHWId { get; set; }

        // Data that changes with each round
        public List<Round> Rounds { get; set; } = null!;
        public List<AdminLogPlayer> AdminLogs { get; set; } = null!;

        public DateTime? LastReadRules { get; set; }

        public List<AdminNote> AdminNotesReceived { get; set; } = null!;
        public List<AdminNote> AdminNotesCreated { get; set; } = null!;
        public List<AdminNote> AdminNotesLastEdited { get; set; } = null!;
        public List<AdminNote> AdminNotesDeleted { get; set; } = null!;
        public List<AdminWatchlist> AdminWatchlistsReceived { get; set; } = null!;
        public List<AdminWatchlist> AdminWatchlistsCreated { get; set; } = null!;
        public List<AdminWatchlist> AdminWatchlistsLastEdited { get; set; } = null!;
        public List<AdminWatchlist> AdminWatchlistsDeleted { get; set; } = null!;
        public List<AdminMessage> AdminMessagesReceived { get; set; } = null!;
        public List<AdminMessage> AdminMessagesCreated { get; set; } = null!;
        public List<AdminMessage> AdminMessagesLastEdited { get; set; } = null!;
        public List<AdminMessage> AdminMessagesDeleted { get; set; } = null!;
        public List<ServerBan> AdminServerBansCreated { get; set; } = null!;
        public List<ServerBan> AdminServerBansLastEdited { get; set; } = null!;
        public List<ServerRoleBan> AdminServerRoleBansCreated { get; set; } = null!;
        public List<ServerRoleBan> AdminServerRoleBansLastEdited { get; set; } = null!;
        public List<RoleWhitelist> JobWhitelists { get; set; } = null!;
        public List<CompanyMember> CompanyMembers { get; set; } = null!; // Mono

        public bool ChatStyleBlocked { get; set; } // WOLFGATE(ChatFormatting): staff stopped the player from styling their chat
    }

    [Table("whitelist")]
    public class Whitelist
    {
        [Required, Key] public Guid UserId { get; set; }
    }

    /// <summary>
    /// List of users who are on the "blacklist". This is a list that may be used by Whitelist implementations to deny access to certain users.
    /// </summary>
    [Table("blacklist")]
    public class Blacklist
    {
        [Required, Key] public Guid UserId { get; set; }
    }

    public class Admin
    {
        [Key] public Guid UserId { get; set; }
        public string? Title { get; set; }

        /// <summary>
        /// If true, the admin is voluntarily deadminned. They can re-admin at any time.
        /// </summary>
        public bool Deadminned { get; set; }

        /// <summary>
        /// If true, the admin is suspended by an admin with <c>PERMISSIONS</c>. They will not have in-game permissions.
        /// </summary>
        public bool Suspended { get; set; }

        public int? AdminRankId { get; set; }
        public AdminRank? AdminRank { get; set; }
        public List<AdminFlag> Flags { get; set; } = default!;
    }

    public class AdminFlag
    {
        public int Id { get; set; }
        public string Flag { get; set; } = default!;
        public bool Negative { get; set; }

        public Guid AdminId { get; set; }
        public Admin Admin { get; set; } = default!;
    }

    public class AdminRank
    {
        public int Id { get; set; }
        public string Name { get; set; } = default!;
        public string ShortName { get; set; } = default!; // Mono

        public List<Admin> Admins { get; set; } = default!;
        public List<AdminRankFlag> Flags { get; set; } = default!;
    }

    public class AdminRankFlag
    {
        public int Id { get; set; }
        public string Flag { get; set; } = default!;

        public int AdminRankId { get; set; }
        public AdminRank Rank { get; set; } = default!;
    }

    public class Round
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        public DateTime? StartDate { get; set; }

        public List<Player> Players { get; set; } = default!;

        public List<AdminLog> AdminLogs { get; set; } = default!;

        [ForeignKey("Server")] public int ServerId { get; set; }
        public Server Server { get; set; } = default!;
    }

    public class Server
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        public string Name { get; set; } = default!;

        [InverseProperty(nameof(Round.Server))]
        public List<Round> Rounds { get; set; } = default!;

        [InverseProperty(nameof(ConnectionLog.Server))]
        public List<ConnectionLog> ConnectionLogs { get; set; } = default!;
    }

    [Index(nameof(Type))]
    public class AdminLog
    {
        [Key, ForeignKey("Round")] public int RoundId { get; set; }

        [Key]
        public int Id { get; set; }

        public Round Round { get; set; } = default!;

        [Required] public LogType Type { get; set; }

        [Required] public LogImpact Impact { get; set; }

        [Required] public DateTime Date { get; set; }

        [Required] public string Message { get; set; } = default!;

        [Required, Column(TypeName = "jsonb")] public JsonDocument Json { get; set; } = default!;

        public List<AdminLogPlayer> Players { get; set; } = default!;
    }

    public class AdminLogPlayer
    {
        [Required, Key] public int RoundId { get; set; }
        [Required, Key] public int LogId { get; set; }

        [Required, Key, ForeignKey("Player")] public Guid PlayerUserId { get; set; }
        public Player Player { get; set; } = default!;

        [ForeignKey("RoundId,LogId")] public AdminLog Log { get; set; } = default!;
    }

    // Used by SS14.Admin
    public interface IBanCommon<TUnban> where TUnban : IUnbanCommon
    {
        int Id { get; set; }
        Guid? PlayerUserId { get; set; }
        NpgsqlInet? Address { get; set; }
        TypedHwid? HWId { get; set; }
        DateTime BanTime { get; set; }
        DateTime? ExpirationTime { get; set; }
        string Reason { get; set; }
        NoteSeverity Severity { get; set; }
        Guid? BanningAdmin { get; set; }
        TUnban? Unban { get; set; }
    }

    // Used by SS14.Admin
    public interface IUnbanCommon
    {
        int Id { get; set; }
        int BanId { get; set; }
        Guid? UnbanningAdmin { get; set; }
        DateTime UnbanTime { get; set; }
    }

    /// <summary>
    /// Flags for use with <see cref="ServerBanExemption"/>.
    /// </summary>
    [Flags]
    public enum ServerBanExemptFlags
    {
        // @formatter:off
        None       = 0,

        /// <summary>
        /// Ban is a datacenter range, connections usually imply usage of a VPN service.
        /// </summary>
        Datacenter = 1 << 0,

        /// <summary>
        /// Ban only matches the IP.
        /// </summary>
        /// <remarks>
        /// Intended use is for users with shared connections. This should not be used as an alternative to <see cref="Datacenter"/>.
        /// </remarks>
        IP = 1 << 1,

        /// <summary>
        /// Ban is an IP range that is only applied for first time joins.
        /// </summary>
        /// <remarks>
        /// Intended for use with residential IP ranges that are often used maliciously.
        /// </remarks>
        BlacklistedRange = 1 << 2,

        /// <summary>
        /// Represents having all possible exemption flags.
        /// </summary>
        All = int.MaxValue,
        // @formatter:on
    }

    /// <summary>
    /// A ban from playing on the server.
    /// If an incoming connection matches any of UserID, IP, or HWID, they will be blocked from joining the server.
    /// </summary>
    /// <remarks>
    /// At least one of UserID, IP, or HWID must be given (otherwise the ban would match nothing).
    /// </remarks>
    [Table("server_ban"), Index(nameof(PlayerUserId))]
    public class ServerBan : IBanCommon<ServerUnban>
    {
        public int Id { get; set; }

        [ForeignKey("Round")]
        public int? RoundId { get; set; }
        public Round? Round { get; set; }

        /// <summary>
        /// The user ID of the banned player.
        /// </summary>
        public Guid? PlayerUserId { get; set; }
        [Required] public TimeSpan PlaytimeAtNote { get; set; }

        /// <summary>
        /// CIDR IP address range of the ban. The whole range can match the ban.
        /// </summary>
        public NpgsqlInet? Address { get; set; }

        /// <summary>
        /// Hardware ID of the banned player.
        /// </summary>
        public TypedHwid? HWId { get; set; }

        /// <summary>
        /// The time when the ban was applied by an administrator.
        /// </summary>
        public DateTime BanTime { get; set; }

        /// <summary>
        /// The time the ban will expire. If null, the ban is permanent and will not expire naturally.
        /// </summary>
        public DateTime? ExpirationTime { get; set; }

        /// <summary>
        /// The administrator-stated reason for applying the ban.
        /// </summary>
        public string Reason { get; set; } = null!;

        /// <summary>
        /// The severity of the incident
        /// </summary>
        public NoteSeverity Severity { get; set; }

        /// <summary>
        /// User ID of the admin that applied the ban.
        /// </summary>
        [ForeignKey("CreatedBy")]
        public Guid? BanningAdmin { get; set; }

        public Player? CreatedBy { get; set; }

        /// <summary>
        /// User ID of the admin that last edited the note
        /// </summary>
        [ForeignKey("LastEditedBy")]
        public Guid? LastEditedById { get; set; }

        public Player? LastEditedBy { get; set; }

        /// <summary>
        /// When the ban was last edited
        /// </summary>
        public DateTime? LastEditedAt { get; set; }

        /// <summary>
        /// Optional flags that allow adding exemptions to the ban via <see cref="ServerBanExemption"/>.
        /// </summary>
        public ServerBanExemptFlags ExemptFlags { get; set; }

        /// <summary>
        /// If present, an administrator has manually repealed this ban.
        /// </summary>
        public ServerUnban? Unban { get; set; }

        /// <summary>
        /// Whether this ban should be automatically deleted from the database when it expires.
        /// </summary>
        /// <remarks>
        /// This isn't done automatically by the game,
        /// you will need to set up something like a cron job to clear this from your database,
        /// using a command like this:
        /// psql -d ss14 -c "DELETE FROM server_ban WHERE auto_delete AND expiration_time &lt; NOW()"
        /// </remarks>
        public bool AutoDelete { get; set; }

        /// <summary>
        /// Whether to display this ban in the admin remarks (notes) panel
        /// </summary>
        public bool Hidden { get; set; }

        public List<ServerBanHit> BanHits { get; set; } = null!;
    }

    /// <summary>
    /// An explicit repeal of a <see cref="ServerBan"/> by an administrator.
    /// Having an entry for a ban neutralizes it.
    /// </summary>
    [Table("server_unban")]
    public class ServerUnban : IUnbanCommon
    {
        [Column("unban_id")] public int Id { get; set; }

        /// <summary>
        /// The ID of ban that is being repealed.
        /// </summary>
        public int BanId { get; set; }

        /// <summary>
        /// The ban that is being repealed.
        /// </summary>
        public ServerBan Ban { get; set; } = null!;

        /// <summary>
        /// The admin that repealed the ban.
        /// </summary>
        public Guid? UnbanningAdmin { get; set; }

        /// <summary>
        /// The time the ban repealed.
        /// </summary>
        public DateTime UnbanTime { get; set; }
    }

    /// <summary>
    /// An exemption for a specific user to a certain type of <see cref="ServerBan"/>.
    /// </summary>
    /// <example>
    /// Certain players may need to be exempted from VPN bans due to issues with their ISP.
    /// We would tag all VPN bans with <see cref="ServerBanExemptFlags.Datacenter"/>,
    /// and then add an exemption for these players to this table with the same flag.
    /// They will only be exempted from VPN bans, other bans (if they manage to get any) will still apply.
    /// </example>
    [Table("server_ban_exemption")]
    public sealed class ServerBanExemption
    {
        /// <summary>
        /// The UserID of the exempted player.
        /// </summary>
        [Key]
        public Guid UserId { get; set; }

        /// <summary>
        /// The ban flags to exempt this player from.
        /// If any bit overlaps <see cref="ServerBan.ExemptFlags"/>, the ban is ignored.
        /// </summary>
        public ServerBanExemptFlags Flags { get; set; }
    }

    [Table("connection_log")]
    public class ConnectionLog
    {
        public int Id { get; set; }

        public Guid UserId { get; set; }
        public string UserName { get; set; } = null!;

        public DateTime Time { get; set; }

        public IPAddress Address { get; set; } = null!;
        public TypedHwid? HWId { get; set; }

        public ConnectionDenyReason? Denied { get; set; }

        /// <summary>
        /// ID of the <see cref="Server"/> that the connection was attempted to.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The default value of this column is set to <c>0</c>, which is the ID of the "<c>unknown</c>" server.
        /// This is intended for old entries (that didn't track this) and if the server name isn't configured.
        /// </para>
        /// </remarks>
        public int ServerId { get; set; }

        public List<ServerBanHit> BanHits { get; set; } = null!;
        public Server Server { get; set; } = null!;

        public float Trust { get; set; }
    }

    public enum ConnectionDenyReason : byte
    {
        Ban = 0,
        Whitelist = 1,
        Full = 2,
        Panic = 3,
        Connected = 4, // Frontier
        /*
         * If baby jail is removed, please reserve this value for as long as can reasonably be done to prevent causing ambiguity in connection denial reasons.
         * Reservation by commenting out the value is likely sufficient for this purpose, but may impact projects which depend on SS14 like SS14.Admin.
         *
         * Edit: It has
         */
        BabyJail = 5, // Frontier: 4<5
        /// Results from rejected connections with external API checking tools
        IPChecks = 6, // Frontier: 5<6
        /// Results from rejected connections who are authenticated but have no modern hwid associated with them.
        NoHwid = 7 // Frontier: 6<7
    }

    public class ServerBanHit
    {
        public int Id { get; set; }

        public int BanId { get; set; }
        public int ConnectionId { get; set; }

        public ServerBan Ban { get; set; } = null!;
        public ConnectionLog Connection { get; set; } = null!;
    }

    [Table("server_role_ban"), Index(nameof(PlayerUserId))]
    public sealed class ServerRoleBan : IBanCommon<ServerRoleUnban>
    {
        public int Id { get; set; }
        public int? RoundId { get; set; }
        public Round? Round { get; set; }
        public Guid? PlayerUserId { get; set; }
        [Required] public TimeSpan PlaytimeAtNote { get; set; }
        public NpgsqlInet? Address { get; set; }
        public TypedHwid? HWId { get; set; }

        public DateTime BanTime { get; set; }

        public DateTime? ExpirationTime { get; set; }

        public string Reason { get; set; } = null!;

        public NoteSeverity Severity { get; set; }
        [ForeignKey("CreatedBy")] public Guid? BanningAdmin { get; set; }
        public Player? CreatedBy { get; set; }

        [ForeignKey("LastEditedBy")] public Guid? LastEditedById { get; set; }
        public Player? LastEditedBy { get; set; }
        public DateTime? LastEditedAt { get; set; }

        public ServerRoleUnban? Unban { get; set; }
        public bool Hidden { get; set; }

        public string RoleId { get; set; } = null!;
    }

    [Table("server_role_unban")]
    public sealed class ServerRoleUnban : IUnbanCommon
    {
        [Column("role_unban_id")] public int Id { get; set; }

        public int BanId { get; set; }
        public ServerRoleBan Ban { get; set; } = null!;

        public Guid? UnbanningAdmin { get; set; }

        public DateTime UnbanTime { get; set; }
    }

    [Table("play_time")]
    public sealed class PlayTime
    {
        [Required, Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        [Required, ForeignKey("player")]
        public Guid PlayerId { get; set; }

        public string Tracker { get; set; } = null!;

        public TimeSpan TimeSpent { get; set; }
    }

    [Table("uploaded_resource_log")]
    public sealed class UploadedResourceLog
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        public DateTime Date { get; set; }

        public Guid UserId { get; set; }

        public string Path { get; set; } = string.Empty;

        public byte[] Data { get; set; } = default!;
    }

    // Note: this interface isn't used by the game, but it *is* used by SS14.Admin.
    // Don't remove! Or face the consequences!
    public interface IAdminRemarksCommon
    {
        public int Id { get; }

        public int? RoundId { get; }
        public Round? Round { get; }

        public Guid? PlayerUserId { get; }
        public Player? Player { get; }
        public TimeSpan PlaytimeAtNote { get; }

        public string Message { get; }

        public Player? CreatedBy { get; }

        public DateTime CreatedAt { get; }

        public Player? LastEditedBy { get; }

        public DateTime? LastEditedAt { get; }
        public DateTime? ExpirationTime { get; }

        public bool Deleted { get; }
    }

    [Index(nameof(PlayerUserId))]
    public class AdminNote : IAdminRemarksCommon
    {
        [Required, Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)] public int Id { get; set; }

        [ForeignKey("Round")] public int? RoundId { get; set; }
        public Round? Round { get; set; }

        [ForeignKey("Player")] public Guid? PlayerUserId { get; set; }
        public Player? Player { get; set; }
        [Required] public TimeSpan PlaytimeAtNote { get; set; }

        [Required, MaxLength(4096)] public string Message { get; set; } = string.Empty;
        [Required] public NoteSeverity Severity { get; set; }

        [ForeignKey("CreatedBy")] public Guid? CreatedById { get; set; }
        public Player? CreatedBy { get; set; }

        [Required] public DateTime CreatedAt { get; set; }

        [ForeignKey("LastEditedBy")] public Guid? LastEditedById { get; set; }
        public Player? LastEditedBy { get; set; }

        [Required] public DateTime? LastEditedAt { get; set; }
        public DateTime? ExpirationTime { get; set; }

        public bool Deleted { get; set; }
        [ForeignKey("DeletedBy")] public Guid? DeletedById { get; set; }
        public Player? DeletedBy { get; set; }
        public DateTime? DeletedAt { get; set; }

        public bool Secret { get; set; }
    }

    [Index(nameof(PlayerUserId))]
    public class AdminWatchlist : IAdminRemarksCommon
    {
        [Required, Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)] public int Id { get; set; }

        [ForeignKey("Round")] public int? RoundId { get; set; }
        public Round? Round { get; set; }

        [ForeignKey("Player")] public Guid? PlayerUserId { get; set; }
        public Player? Player { get; set; }
        [Required] public TimeSpan PlaytimeAtNote { get; set; }

        [Required, MaxLength(4096)] public string Message { get; set; } = string.Empty;

        [ForeignKey("CreatedBy")] public Guid? CreatedById { get; set; }
        public Player? CreatedBy { get; set; }

        [Required] public DateTime CreatedAt { get; set; }

        [ForeignKey("LastEditedBy")] public Guid? LastEditedById { get; set; }
        public Player? LastEditedBy { get; set; }

        [Required] public DateTime? LastEditedAt { get; set; }
        public DateTime? ExpirationTime { get; set; }

        public bool Deleted { get; set; }
        [ForeignKey("DeletedBy")] public Guid? DeletedById { get; set; }
        public Player? DeletedBy { get; set; }
        public DateTime? DeletedAt { get; set; }
    }

    [Index(nameof(PlayerUserId))]
    public class AdminMessage : IAdminRemarksCommon
    {
        [Required, Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)] public int Id { get; set; }

        [ForeignKey("Round")] public int? RoundId { get; set; }
        public Round? Round { get; set; }

        [ForeignKey("Player")]
        public Guid? PlayerUserId { get; set; }
        public Player? Player { get; set; }
        [Required] public TimeSpan PlaytimeAtNote { get; set; }

        [Required, MaxLength(4096)] public string Message { get; set; } = string.Empty;

        [ForeignKey("CreatedBy")] public Guid? CreatedById { get; set; }
        public Player? CreatedBy { get; set; }

        [Required] public DateTime CreatedAt { get; set; }

        [ForeignKey("LastEditedBy")] public Guid? LastEditedById { get; set; }
        public Player? LastEditedBy { get; set; }

        public DateTime? LastEditedAt { get; set; }
        public DateTime? ExpirationTime { get; set; }

        public bool Deleted { get; set; }
        [ForeignKey("DeletedBy")] public Guid? DeletedById { get; set; }
        public Player? DeletedBy { get; set; }
        public DateTime? DeletedAt { get; set; }

        /// <summary>
        /// Whether the message has been seen at least once by the player.
        /// </summary>
        public bool Seen { get; set; }

        /// <summary>
        /// Whether the message has been dismissed permanently by the player.
        /// </summary>
        public bool Dismissed { get; set; }
    }

    [PrimaryKey(nameof(PlayerUserId), nameof(RoleId))]
    public class RoleWhitelist
    {
        [Required, ForeignKey("Player")]
        public Guid PlayerUserId { get; set; }
        public Player Player { get; set; } = default!;

        [Required]
        public string RoleId { get; set; } = default!;
    }

    /// <summary>
    /// Defines a template that admins can use to quickly fill out ban information.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This information is not currently used by the game itself, but it is used by SS14.Admin.
    /// </para>
    /// </remarks>
    public sealed class BanTemplate
    {
        public int Id { get; set; }

        /// <summary>
        /// Title of the ban template. This is purely for reference by admins and not copied into the ban.
        /// </summary>
        public required string Title { get; set; }

        /// <summary>
        /// How long the ban should last. 0 for permanent.
        /// </summary>
        public TimeSpan Length { get; set; }

        /// <summary>
        /// The reason for the ban.
        /// </summary>
        /// <seealso cref="ServerBan.Reason"/>
        public string Reason { get; set; } = "";

        /// <summary>
        /// Exemptions granted to the ban.
        /// </summary>
        /// <seealso cref="ServerBan.ExemptFlags"/>
        public ServerBanExemptFlags ExemptFlags { get; set; }

        /// <summary>
        /// Severity of the ban
        /// </summary>
        /// <seealso cref="ServerBan.Severity"/>
        public NoteSeverity Severity { get; set; }

        /// <summary>
        /// Ban will be automatically deleted once expired.
        /// </summary>
        /// <seealso cref="ServerBan.AutoDelete"/>
        public bool AutoDelete { get; set; }

        /// <summary>
        /// Ban is not visible to players in the remarks menu.
        /// </summary>
        /// <seealso cref="ServerBan.Hidden"/>
        public bool Hidden { get; set; }
    }

    /// <summary>
    /// A hardware ID value together with its <see cref="HwidType"/>.
    /// </summary>
    /// <seealso cref="ImmutableTypedHwid"/>
    [Owned]
    public sealed class TypedHwid
    {
        public byte[] Hwid { get; set; } = default!;
        public HwidType Type { get; set; }

        [return: NotNullIfNotNull(nameof(immutable))]
        public static implicit operator TypedHwid?(ImmutableTypedHwid? immutable)
        {
            if (immutable == null)
                return null;

            return new TypedHwid
            {
                Hwid = immutable.Hwid.ToArray(),
                Type = immutable.Type,
            };
        }

        [return: NotNullIfNotNull(nameof(hwid))]
        public static implicit operator ImmutableTypedHwid?(TypedHwid? hwid)
        {
            if (hwid == null)
                return null;

            return new ImmutableTypedHwid(hwid.Hwid.ToImmutableArray(), hwid.Type);
        }
    }


    /// <summary>
    ///  Cache for the IPIntel system
    /// </summary>
    public class IPIntelCache
    {
        public int Id { get; set; }

        /// <summary>
        /// The IP address (duh). This is made unique manually for psql cause of ef core bug.
        /// </summary>
        public IPAddress Address { get; set; } = null!;

        /// <summary>
        /// Date this record was added. Used to check if our cache is out of date.
        /// </summary>
        public DateTime Time { get; set; }

        /// <summary>
        /// The score IPIntel returned
        /// </summary>
        public float Score { get; set; }
    }

    // Mono-Start
    [PrimaryKey(nameof(PlayerUserId), nameof(CompanyId))]
    public class CompanyMember
    {
        [Required, ForeignKey("Player")]
        public Guid PlayerUserId { get; set; }
        public Player Player { get; set; } = default!;
        public bool Owner { get; set; } = false;

        [Required]
        public string CompanyId { get; set; } = default!;
    }
    // Mono-End

    // Wayfarer Safety Deposit Box Tables
    public class WayfarerSafetyDepositBox
    {
        [Key]
        public int Id { get; set; }

        /// <summary>
        /// Unique identifier for this deposit box
        /// </summary>
        public Guid BoxId { get; set; }

        /// <summary>
        /// The user ID of the owner
        /// </summary>
        public Guid OwnerUserId { get; set; }

        /// <summary>
        /// The character profile index (slot number) of the owner
        /// </summary>
        public int CharacterIndex { get; set; }

        /// <summary>
        /// Display name of the owner when the box was created
        /// </summary>
        [Required]
        public string OwnerName { get; set; } = null!;

        /// <summary>
        /// Optional nickname for the box (from label)
        /// </summary>
        public string? Nickname { get; set; }

        /// <summary>
        /// Entity prototype for the box.
        /// </summary>
        [Required]
        public string ProtoId { get; set; } = null!;

        /// <summary>
        /// When the box was purchased
        /// </summary>
        public DateTime PurchaseDate { get; set; }

        /// <summary>
        /// When the box was last withdrawn from the console. Null if currently stored in database.
        /// Used to track boxes that are "in the world" vs "safely stored".
        /// </summary>
        public DateTime? LastWithdrawn { get; set; }

        /// <summary>
        /// The round ID when the box was last withdrawn. Null if currently stored in database.
        /// Used to detect if a box was lost (withdrawn in a previous round but never deposited back).
        /// </summary>
        public int? LastWithdrawnRoundId { get; set; }

        /// <summary>
        /// Items stored in this box
        /// </summary>
        public List<WayfarerSafetyDepositBoxItem> Items { get; set; } = new();
    }

    public class WayfarerSafetyDepositBoxItem
    {
        [Key]
        public int Id { get; set; }

        /// <summary>
        /// Foreign key to the deposit box
        /// </summary>
        public int BoxId { get; set; }

        public WayfarerSafetyDepositBox Box { get; set; } = null!;

        /// <summary>
        /// Serialized entity data (YAML format)
        /// </summary>
        [Required]
        public string EntityData { get; set; } = null!;

        /// <summary>
        /// When this item was deposited
        /// </summary>
        public DateTime DepositDate { get; set; }
    }

    // WOLFGATE(CustomMarkings) START: player-drawn marking art and each player's library of it
    /// <summary>
    /// The art of a custom marking, stored once however many players and characters use it. A row outlives the
    /// library entries that point at it, as saved characters refer to art by hash; the server's cleanup deletes
    /// rows that nothing has used for long enough.
    /// </summary>
    public class WolfgateCustomMarkingArt
    {
        /// <summary>Hash of the art: its pixels, and its frame times and erase mask when it has them.</summary>
        [Key, MaxLength(64)]
        public string Hash { get; set; } = null!;

        /// <summary>The four facings of every frame as one PNG sheet.</summary>
        [Required]
        public byte[] Png { get; set; } = null!;

        /// <summary>
        /// How long each frame of an animated marking shows: two bytes of milliseconds for each frame, low byte
        /// first. Null for a still marking.
        /// </summary>
        public byte[]? FrameTimes { get; set; }

        /// <summary>The pixels of the body the marking erases, a bit for each pixel of each facing. Null for none.</summary>
        public byte[]? Erase { get; set; }

        /// <summary>The pixels that glow, a bit for each pixel of each facing of each frame. Null for none.</summary>
        public byte[]? Glow { get; set; }

        /// <summary>The size of one facing: 32, or 64 for art drawn on a 64 pixel custom body.</summary>
        public int Canvas { get; set; } = 32;

        /// <summary>The player who first saved this art.</summary>
        public Guid UploaderUserId { get; set; }

        public DateTime UploadedAt { get; set; }

        /// <summary>Set by an admin: the art is no longer sent to anyone, and can't be saved again.</summary>
        public bool Blocked { get; set; }

        /// <summary>
        /// When the server's cleanup first found nothing using this art: no library holds it and no saved character
        /// wears it. Null while it is in use, or not looked at yet.
        /// </summary>
        public DateTime? UnusedSince { get; set; }
    }

    /// <summary>One marking in a player's library.</summary>
    public class WolfgateCustomMarking
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        [Required, MaxLength(32)]
        public string Name { get; set; } = null!;

        [Required, MaxLength(64)]
        public string ArtHash { get; set; } = null!;

        public WolfgateCustomMarkingArt Art { get; set; } = null!;

        /// <summary>Where the marking is drawn on a body (CustomMarkingPlacement).</summary>
        public int Placement { get; set; }

        /// <summary>
        /// The character slot the marking is offered to, or null for every character. Deleting the character makes
        /// it null.
        /// </summary>
        public int? Slot { get; set; }

        public DateTime UpdatedAt { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(BodyRig) START: player-made bodies and each player's library of them
    /// <summary>
    /// A custom body, stored once however many players and characters use it. A row outlives the library entries
    /// that point at it, as saved characters refer to bodies by hash; the server's cleanup deletes rows nothing
    /// has used for long enough.
    /// </summary>
    public class WolfgateBodyRig
    {
        /// <summary>Hash of the body's raw encoding.</summary>
        [Key, MaxLength(64)]
        public string Hash { get; set; } = null!;

        /// <summary>The body as BodyRigCodec encodes it, with each part's sheet as a PNG.</summary>
        [Required]
        public byte[] Data { get; set; } = null!;

        /// <summary>The player who first saved this body.</summary>
        public Guid UploaderUserId { get; set; }

        public DateTime UploadedAt { get; set; }

        /// <summary>Set by an admin: the body is no longer sent to anyone, and can't be saved again.</summary>
        public bool Blocked { get; set; }

        /// <summary>Set by an admin: no player can share the body, though those who have it keep it.</summary>
        public bool Unlisted { get; set; }

        /// <summary>When the cleanup first found nothing using this body; null while in use or not looked at yet.</summary>
        public DateTime? UnusedSince { get; set; }

        /// <summary>Whether it was stored as a change to an entry its player already had, which no daily limit counts.</summary>
        public bool Revision { get; set; }
    }

    /// <summary>One body in a player's library, or a part kept to add to bodies.</summary>
    public class WolfgateBodyRigEntry
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        [Required, MaxLength(32)]
        public string Name { get; set; } = null!;

        [Required, MaxLength(64)]
        public string BodyHash { get; set; } = null!;

        public WolfgateBodyRig Body { get; set; } = null!;

        /// <summary>The character slot it is offered to, or null for every character.</summary>
        public int? Slot { get; set; }

        public DateTime UpdatedAt { get; set; }

        /// <summary>Whether it is a part, not a whole body.</summary>
        public bool Part { get; set; }

        /// <summary>When it was shared with every player on the server; null while it isn't.</summary>
        public DateTime? PublishedAt { get; set; }
    }

    /// <summary>A player admins don't let share bodies and parts.</summary>
    public class WolfgateBodyRigSharingBan
    {
        [Key]
        public Guid PlayerUserId { get; set; }

        /// <summary>The name of the admin.</summary>
        [Required, MaxLength(64)]
        public string BannedBy { get; set; } = null!;

        public DateTime BannedAt { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(Feedback) START: player bug reports and suggestions, read by the SSymphony panel
    /// <summary>
    /// A bug report or suggestion a player sent from the game, read by the SSymphony panel. Staff move
    /// <see cref="Status"/> on, through /symphony/feedback/status or by writing the row, and the game tells the player.
    /// </summary>
    public class WolfgateFeedbackReport
    {
        [Key]
        public int Id { get; set; }

        /// <summary>"bug", "suggestion" or "survey" (the end of shift survey).</summary>
        [Required, MaxLength(16)]
        public string Kind { get; set; } = null!;

        /// <summary>The area the player filed it under (FeedbackRules.Categories).</summary>
        [Required, MaxLength(32)]
        public string Category { get; set; } = null!;

        /// <summary>"minor", "major" or "blocking" as the player rated a bug. Null for a suggestion.</summary>
        [MaxLength(16)]
        public string? Severity { get; set; }

        [Required, MaxLength(100)]
        public string Title { get; set; } = null!;

        [Required]
        public string Description { get; set; } = null!;

        /// <summary>How to make a bug happen again, when the player said.</summary>
        public string? Steps { get; set; }

        /// <summary>What the player expected instead, when they said.</summary>
        public string? Expected { get; set; }

        /// <summary>Surveys: how much the player enjoyed the shift, 1 to 5. Null for other kinds.</summary>
        public int? Rating { get; set; }

        /// <summary>Surveys: what frustrated the player. Their answer on issues they hit is the description.</summary>
        public string? Frustrations { get; set; }

        public Guid PlayerUserId { get; set; }

        /// <summary>The player's account name when they sent it.</summary>
        [Required, MaxLength(64)]
        public string PlayerName { get; set; } = null!;

        public DateTime CreatedAt { get; set; }

        /// <summary>The round it was sent in; 0 before the first round.</summary>
        public int RoundId { get; set; }

        [Required, MaxLength(128)]
        public string ServerName { get; set; } = null!;

        /// <summary>build.version of the server: the commit a published build was made from. Empty on a dev build.</summary>
        [Required, MaxLength(128)]
        public string BuildVersion { get; set; } = null!;

        /// <summary>Everything the server and client could say about the moment, as JSON (see the module README).</summary>
        [Required, Column(TypeName = "jsonb")]
        public string Context { get; set; } = null!;

        /// <summary>A JPEG or PNG of the player's screen, when they attached one.</summary>
        public byte[]? Screenshot { get; set; }

        /// <summary>"pending" when sent, then "checked", "fixed" or "non_issue" (FeedbackRules.Statuses).</summary>
        [Required, MaxLength(16)]
        public string Status { get; set; } = "pending";

        /// <summary>What staff wrote to the player about it, shown with the status.</summary>
        public string? StaffMessage { get; set; }

        public DateTime? StatusChangedAt { get; set; }

        /// <summary>
        /// True while the player has yet to be told of the status. Whoever changes the status sets it; the game
        /// shows the notice, at login if need be, and clears it once the player has closed it.
        /// </summary>
        public bool NotifyPlayer { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(Companies) START: player-run companies, their ranks, members and ledger
    /// <summary>A player-run company. Its owner is a member character with no rank.</summary>
    public class WolfgateCompany
    {
        [Key]
        public int Id { get; set; }

        [Required, MaxLength(32)]
        public string Name { get; set; } = null!;

        [Required, MaxLength(5)]
        public string Tag { get; set; } = null!;

        [Required, MaxLength(1024)]
        public string Description { get; set; } = "";

        /// <summary>The company colour as #RRGGBB.</summary>
        [Required, MaxLength(9)]
        public string Colour { get; set; } = "#FFFFFF";

        /// <summary>Profile id of the owning character.</summary>
        public int OwnerProfileId { get; set; }

        public long Balance { get; set; }

        /// <summary>Percent of members' earnings paid into the account.</summary>
        public int Cut { get; set; }

        public bool Recruiting { get; set; }

        /// <summary>Set by an admin: no credits move in or out.</summary>
        public bool Frozen { get; set; }

        /// <summary>The 32x32 logo as raw RGBA bytes; null for none.</summary>
        public byte[]? Logo { get; set; }

        /// <summary>Counts logo changes, so clients know when to fetch it again.</summary>
        public int LogoVersion { get; set; }

        /// <summary>Set by an admin: the company can't change its art.</summary>
        public bool ArtLocked { get; set; }

        /// <summary>What a member pays into the account to launch a company ship.</summary>
        public int LaunchFee { get; set; }

        /// <summary>The owner's own rank title; empty for the default.</summary>
        [Required, MaxLength(32)]
        public string OwnerTitle { get; set; } = "";

        /// <summary>The owner's base job; empty for the default.</summary>
        [Required, MaxLength(64)]
        public string OwnerJob { get; set; } = "";

        /// <summary>The owner's 8x8 job icon as raw RGBA bytes; null for none.</summary>
        public byte[]? OwnerIcon { get; set; }

        public int OwnerIconVersion { get; set; }

        /// <summary>The rank anyone may join at without applying; null when joining needs an invitation or application.</summary>
        public int? OpenRankId { get; set; }

        /// <summary>Set by the owner: only members see who is in the company.</summary>
        public bool Private { get; set; }

        /// <summary>Loadout prototype ids issued to the owner, comma-separated.</summary>
        [Required, MaxLength(2048)]
        public string OwnerLoadout { get; set; } = "";

        public DateTime CreatedAt { get; set; }

        public List<WolfgateCompanyRank> Ranks { get; set; } = null!;
        public List<WolfgateCompanyMember> Members { get; set; } = null!;
    }

    /// <summary>A rank in a company, in a tree under the owner.</summary>
    public class WolfgateCompanyRank
    {
        [Key]
        public int Id { get; set; }

        public int CompanyId { get; set; }
        public WolfgateCompany Company { get; set; } = null!;

        /// <summary>The rank this one answers to, which manages it; null for directly under the owner.</summary>
        public int? ParentRankId { get; set; }
        public WolfgateCompanyRank? ParentRank { get; set; }

        /// <summary>Place in the company's list, which runs level by level from the owner; it sorts ranks and gives no authority.</summary>
        public int Order { get; set; }

        [Required, MaxLength(32)]
        public string Title { get; set; } = null!;

        /// <summary>WGCompanyPermissions flags.</summary>
        public int Permissions { get; set; }

        public int Wage { get; set; }

        public int WithdrawCap { get; set; }

        [Required, MaxLength(64)]
        public string BaseJob { get; set; } = null!;

        /// <summary>The 8x8 job icon as raw RGBA bytes; null for the base job's own.</summary>
        public byte[]? Icon { get; set; }

        public int IconVersion { get; set; }

        /// <summary>Loadout prototype ids issued at each spawn, comma-separated.</summary>
        [Required, MaxLength(2048)]
        public string Loadout { get; set; } = "";
    }

    /// <summary>A character's membership; one company per character.</summary>
    public class WolfgateCompanyMember
    {
        [Key]
        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;

        public int CompanyId { get; set; }
        public WolfgateCompany Company { get; set; } = null!;

        /// <summary>Null for the owner.</summary>
        public int? RankId { get; set; }

        public DateTime JoinedAt { get; set; }

        /// <summary>Played seconds not yet paid a wage.</summary>
        public int UnpaidSeconds { get; set; }

        public int WithdrawnToday { get; set; }

        /// <summary>The UTC day WithdrawnToday counts.</summary>
        public DateTime WithdrawDay { get; set; }
    }

    /// <summary>One movement of credits in or out of a company's account.</summary>
    public class WolfgateCompanyLedger
    {
        [Key]
        public int Id { get; set; }

        public int CompanyId { get; set; }
        public WolfgateCompany Company { get; set; } = null!;

        public DateTime Time { get; set; }

        /// <summary>WGCompanyLedgerKind.</summary>
        public int Kind { get; set; }

        public long Amount { get; set; }

        public long BalanceAfter { get; set; }

        public int? ActorProfileId { get; set; }

        [Required, MaxLength(64)]
        public string ActorName { get; set; } = "";

        [Required, MaxLength(128)]
        public string Note { get; set; } = "";
    }

    // WOLFGATE END

    // WOLFGATE(Shards) START: zones that live on disk, and which file of each counts
    /// <summary>One zone. What is in it is a file in the server's data folder.</summary>
    public class WolfgateShard
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
        public Guid Id { get; set; }

        /// <summary>The server's row in the server table. The files are on that server's disk.</summary>
        public int ServerId { get; set; }

        /// <summary>The wgShardKind it was made as.</summary>
        [Required, MaxLength(128)]
        public string Kind { get; set; } = "";

        /// <summary>The number its ground was made from.</summary>
        public int Seed { get; set; }

        /// <summary>The file that counts. Every other one is an older state of the zone.</summary>
        [Required, MaxLength(64)]
        public string File { get; set; } = "";

        /// <summary>All of its files as a JSON list. The last one counts.</summary>
        [Required]
        public string Files { get; set; } = "[]";

        /// <summary>
        /// The files that counted when the last rounds began, as a JSON list, oldest first. They stay on disk so that a round
        /// rollback can go back to them.
        /// </summary>
        [Required]
        public string Rounds { get; set; } = "[]";

        /// <summary>Whose bodies are in each file, as a JSON object of user ids by file.</summary>
        [Required]
        public string People { get; set; } = "{}";

        /// <summary>
        /// What the game mode has to know of the zone while it is on disk, such as whose home it is, as a JSON object by file.
        /// </summary>
        [Required]
        public string Notes { get; set; } = "{}";

        /// <summary>How many things were in it when it was last saved.</summary>
        public int Things { get; set; }

        public DateTime ChangedAt { get; set; }

        /// <summary>When it was deleted, or null. The row and the files go a week later.</summary>
        public DateTime? DeletedAt { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(Dials) START: what staff changed about a server's settings, and the history of it
    /// <summary>What staff set one dial of one server to. A dial at its default has no row.</summary>
    public class WolfgateDial
    {
        [Key]
        public int Id { get; set; }

        /// <summary>The server's row in the server table. Two servers on one database each have settings of their own.</summary>
        public int ServerId { get; set; }

        [Required, MaxLength(200)]
        public string Dial { get; set; } = "";

        [Required, MaxLength(500)]
        public string Value { get; set; } = "";

        [Required, MaxLength(128)]
        public string ChangedBy { get; set; } = "";

        public DateTime ChangedAt { get; set; }
    }

    /// <summary>One change of a dial. Null stands for the default.</summary>
    public class WolfgateDialChange
    {
        [Key]
        public int Id { get; set; }

        public int ServerId { get; set; }

        [Required, MaxLength(200)]
        public string Dial { get; set; } = "";

        [MaxLength(500)]
        public string? OldValue { get; set; }

        [MaxLength(500)]
        public string? NewValue { get; set; }

        [Required, MaxLength(128)]
        public string ChangedBy { get; set; } = "";

        public DateTime ChangedAt { get; set; }

        /// <summary>Why, in the words of whoever changed it, or empty.</summary>
        [Required, MaxLength(300)]
        public string Note { get; set; } = "";
    }
    // WOLFGATE END

    // WOLFGATE(GhostHide) START: whom players hid from their own ghost
    /// <summary>One player hidden from another player's ghost until staff undo it.</summary>
    public class WolfgateGhostHide
    {
        [Key]
        public int Id { get; set; }

        /// <summary>Who hid them.</summary>
        public Guid PlayerUserId { get; set; }

        public Guid HiddenUserId { get; set; }

        /// <summary>The character of each at the time.</summary>
        [Required, MaxLength(128)]
        public string PlayerCharacter { get; set; } = "";

        [Required, MaxLength(128)]
        public string HiddenCharacter { get; set; } = "";

        /// <summary>What the player wrote for staff, or empty.</summary>
        [Required, MaxLength(300)]
        public string Note { get; set; } = "";

        public DateTime CreatedAt { get; set; }

        /// <summary>When the player asked staff to undo it, or null.</summary>
        public DateTime? RequestedAt { get; set; }

        /// <summary>When staff undid it while the player was away. The row goes once the player is told.</summary>
        public DateTime? UndoneAt { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(BalanceStats) START: fight statistics by weapon, with nothing in them that names anyone
    /// <summary>What one weapon did in one round to one kind of target in one kind of armor.</summary>
    public class WolfgateBalanceFight
    {
        [Key]
        public long Id { get; set; }

        public int RoundId { get; set; }

        /// <summary>The UTC day the round's first fight was on. Rows are deleted by it.</summary>
        public DateTime Day { get; set; }

        /// <summary>Prototype of the gun, blade, grenade or, for claws and fists, the attacker.</summary>
        [Required, MaxLength(128)]
        public string Weapon { get; set; } = "";

        /// <summary>Prototype of the bullet, beam or round, or empty.</summary>
        [Required, MaxLength(128)]
        public string Ammo { get; set; } = "";

        /// <summary>"melee", "natural", "gun", "hitscan", "thrown", "explosion", "shipgun" or "other".</summary>
        [Required, MaxLength(16)]
        public string Kind { get; set; } = "";

        /// <summary>"player", "npc" or "mob".</summary>
        [Required, MaxLength(16)]
        public string TargetKind { get; set; } = "";

        /// <summary>Prototype in the target's outer clothing slot, or empty.</summary>
        [Required, MaxLength(128)]
        public string TargetOuter { get; set; } = "";

        /// <summary>Whether that is a hardsuit or a modsuit.</summary>
        public bool TargetHardsuit { get; set; }

        /// <summary>"player", "npc" or "other", such as a turret, a mine or nobody.</summary>
        [Required, MaxLength(16)]
        public string AttackerKind { get; set; } = "";

        /// <summary>Species of a humanoid attacker, "Rare" when too few players of it fought, or empty.</summary>
        [Required, MaxLength(64)]
        public string AttackerSpecies { get; set; } = "";

        /// <summary>Whether attacker and target were on the same side.</summary>
        public bool Friendly { get; set; }

        public int Hits { get; set; }

        /// <summary>Damage dealt after armor.</summary>
        public double Damage { get; set; }

        /// <summary>Targets this weapon put down.</summary>
        public int Downs { get; set; }

        /// <summary>Targets this weapon killed.</summary>
        public int Kills { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(SideServer) START: who shares the database, who holds each account, and the money between servers
    /// <summary>A game server that shares this database with others, and its sign of life.</summary>
    public class WolfgateSideServer
    {
        /// <summary>Its row in the server table.</summary>
        [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
        public int ServerId { get; set; }

        /// <summary>WGSideRole.</summary>
        public int Role { get; set; }

        /// <summary>The run that is or was at work.</summary>
        public Guid Instance { get; set; }

        /// <summary>Until when it counts as running. Null once it has stopped.</summary>
        public DateTime? AliveUntil { get; set; }

        // WOLFGATE(Crossing): whether there is room on it, and where it is
        public int Players { get; set; }

        /// <summary>How many it takes. 0 if nobody can come over now.</summary>
        public int Cap { get; set; }

        /// <summary>What a client connects to, such as ss14://example.com:1212.</summary>
        [MaxLength(256)]
        public string? Address { get; set; }
    }

    // WOLFGATE(Crossing): people on their way between two servers
    /// <summary>Somebody who walked from one server to the other, with all they took along.</summary>
    public class WolfgateCrossing
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
        public Guid Id { get; set; }

        public Guid UserId { get; set; }

        /// <summary>The character. Its profile may be deleted since.</summary>
        public int ProfileId { get; set; }

        public int FromServerId { get; set; }

        /// <summary>WGSideRole of the server they are on their way to.</summary>
        public int ToRole { get; set; }

        /// <summary>The planet they left from and come out on.</summary>
        [Required, MaxLength(64)]
        public string Planet { get; set; } = "";

        /// <summary>The number of their body. A file from before this still has that body, and it no longer counts there.</summary>
        public Guid Body { get; set; }

        /// <summary>The body and what it wears and carries, packed.</summary>
        [Required]
        public byte[] Data { get; set; } = Array.Empty<byte>();

        public DateTime LeftAt { get; set; }

        /// <summary>When they were unpacked last, where, and by which run of that server. Here again if they never got over.</summary>
        public DateTime? ArrivedAt { get; set; }

        public int? ArrivedServerId { get; set; }

        public Guid? ArrivedInstance { get; set; }

        /// <summary>
        /// When the other server had them in a file of its own, or has nothing to keep of them beyond the round. Until then a
        /// crash there would lose them, so the next run unpacks them again.
        /// </summary>
        public DateTime? SettledAt { get; set; }
    }

    /// <summary>The server that holds an account. Only that one writes the account's characters.</summary>
    public class WolfgateAccountLease
    {
        [Key]
        public Guid UserId { get; set; }

        public int ServerId { get; set; }

        /// <summary>The run of the server that took it.</summary>
        public Guid Instance { get; set; }

        public DateTime Since { get; set; }

        /// <summary>When its player last asked for their characters on another server.</summary>
        public DateTime? Wanted { get; set; }
    }

    /// <summary>Money for a character whose account another server held. It is paid into the bank once.</summary>
    public class WolfgateSideMail
    {
        [Key]
        public int Id { get; set; }

        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;

        /// <summary>The server that sent it, whose doing the payment is.</summary>
        public int ServerId { get; set; }

        /// <summary>Whether that was a side server, which counts it among what it added to the bank.</summary>
        public bool FromSide { get; set; }

        public int Amount { get; set; }

        /// <summary>WGBankLedgerKind.</summary>
        public int Kind { get; set; }

        [MaxLength(128)]
        public string Note { get; set; } = "";

        public DateTime Time { get; set; }
    }

    /// <summary>What a side server has added to a character's bank in all. A round rollback reads it.</summary>
    [PrimaryKey(nameof(ServerId), nameof(ProfileId))]
    public class WolfgateSideTotal
    {
        public int ServerId { get; set; }

        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;

        public long Total { get; set; }
    }

    /// <summary>What a character has in a side server's own money.</summary>
    [PrimaryKey(nameof(ServerId), nameof(ProfileId))]
    public class WolfgateSideWallet
    {
        public int ServerId { get; set; }

        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;

        public int Balance { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(BankLedger) START: one movement of credits in or out of a character's bank account
    public class WolfgateBankLedger
    {
        [Key]
        public int Id { get; set; }

        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;

        public DateTime Time { get; set; }

        /// <summary>WGBankLedgerKind.</summary>
        public int Kind { get; set; }

        /// <summary>The server it happened on, where several share the database.</summary>
        public int? ServerId { get; set; } // WOLFGATE(SideServer)

        /// <summary>Credits in (positive) or out (negative).</summary>
        public long Amount { get; set; }

        public long BalanceAfter { get; set; }

        /// <summary>What it was for, such as a ship's or a part's name.</summary>
        [Required, MaxLength(128)]
        public string Note { get; set; } = "";
    }
    // WOLFGATE END

    // WOLFGATE(Contracts) START: a character's standing with one contractor of the contract board
    public class WolfgateContractStanding
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        [Required, MaxLength(64)]
        public string CharacterName { get; set; } = "";

        [Required, MaxLength(64)]
        public string Contractor { get; set; } = "";

        public int Points { get; set; }

        /// <summary>The last round its drift toward neutral was applied in.</summary>
        public int LastRound { get; set; }

        /// <summary>Favours the contractor owes the character, spent on the board.</summary>
        public int Favours { get; set; }

        /// <summary>The highest standing the character has held, so a rank reached again earns no second favour.</summary>
        public int Peak { get; set; }

        public DateTime Updated { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(Contracts) START: how many chapters of one contract story a character has finished
    /// <summary>One character's place in one contract story.</summary>
    public class WolfgateContractStory
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        [Required, MaxLength(64)]
        public string CharacterName { get; set; } = "";

        [Required, MaxLength(64)]
        public string Story { get; set; } = "";

        /// <summary>Chapters finished, in order; the story is done when it equals the story's chapter count.</summary>
        public int Chapters { get; set; }

        public DateTime Updated { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(GameHub) START: a player's best score on one level of a hub game
    public class WolfgateGameScore
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        [Required, MaxLength(64)]
        public string PlayerName { get; set; } = "";

        [Required, MaxLength(64)]
        public string Game { get; set; } = "";

        public int Level { get; set; }

        public int Score { get; set; }

        public DateTime Time { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(Companies) START: a company's ship licences
    /// <summary>A company's permanent right to launch one copy of a ship design each round.</summary>
    public class WolfgateCompanyLicence
    {
        [Key]
        public int Id { get; set; }

        public int CompanyId { get; set; }
        public WolfgateCompany Company { get; set; } = null!;

        [Required, MaxLength(64)]
        public string Vessel { get; set; } = null!;

        public long PricePaid { get; set; }

        public DateTime BoughtAt { get; set; }

        /// <summary>The name this ship launches under, kept between rounds.</summary>
        [Required, MaxLength(64)]
        public string ShipName { get; set; } = string.Empty;
    }

    /// <summary>A staff warning to a company, or the reason it was locked.</summary>
    public class WolfgateCompanyNotice
    {
        [Key]
        public int Id { get; set; }

        public int CompanyId { get; set; }
        public WolfgateCompany Company { get; set; } = null!;

        /// <summary>WGCompanyNoticeKind.</summary>
        public int Kind { get; set; }

        public DateTime Time { get; set; }

        [Required, MaxLength(500)]
        public string Text { get; set; } = "";

        /// <summary>Who sent it, for staff; never shown to players.</summary>
        [Required, MaxLength(64)]
        public string Staff { get; set; } = "";

        /// <summary>When the owner acknowledged it; null until then.</summary>
        public DateTime? AcknowledgedAt { get; set; }
    }

    /// <summary>A character's request to join a company, with the rank they want and why.</summary>
    public class WolfgateCompanyApplication
    {
        [Key]
        public int Id { get; set; }

        public int CompanyId { get; set; }
        public WolfgateCompany Company { get; set; } = null!;

        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;

        /// <summary>The rank asked for; null for any.</summary>
        public int? RankId { get; set; }

        [Required, MaxLength(500)]
        public string Message { get; set; } = "";

        public DateTime CreatedAt { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(RaceSkrell) START: the book a Skrell keeps from round to round
    /// <summary>One page of a character's chronicle, written in one round.</summary>
    public class WolfgateChronicleEntry
    {
        [Key]
        public int Id { get; set; }

        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;

        public int RoundId { get; set; }

        public DateTime Time { get; set; }

        [Required, MaxLength(400)]
        public string Text { get; set; } = "";

        /// <summary>The names people signed it with, one to a line.</summary>
        [Required, MaxLength(700)]
        public string Signatures { get; set; } = "";
    }
    // WOLFGATE END

    // WOLFGATE(FactionLock) START: per-character faction lock
    /// <summary>A character's locked faction; one per character, cleared only by an admin.</summary>
    public class WolfgateCharacterFaction
    {
        [Key]
        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;

        [Required, MaxLength(64)]
        public string Faction { get; set; } = string.Empty;

        public DateTime LockedAt { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(Photography) START: photo images and saved albums
    /// <summary>A photo's image, stored once under its hash.</summary>
    public class WolfgatePhoto
    {
        [Key, MaxLength(64)]
        public string Hash { get; set; } = null!;

        [Required]
        public byte[] Png { get; set; } = null!;

        public int Width { get; set; }

        public int Height { get; set; }

        /// <summary>The player who took it, or null for a photo with no player behind it.</summary>
        public Guid? AuthorUserId { get; set; }

        public int? RoundId { get; set; }

        public DateTime CreatedAt { get; set; }

        /// <summary>When the cleanup first found nothing holding it, or null while something does.</summary>
        public DateTime? UnusedSince { get; set; }
    }

    /// <summary>A character's photo album with its photos, saved through the round.</summary>
    public class WolfgatePhotoAlbum
    {
        [Key]
        public Guid AlbumId { get; set; }

        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;

        /// <summary>The album entity, serialized.</summary>
        [Required]
        public string Data { get; set; } = null!;

        public int RoundId { get; set; }

        public DateTime UpdatedAt { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(Census) START: censuses staff set up from the SSymphony panel, and the players' answers
    /// <summary>A census: questions put to every player once. The panel reads this table; the game writes it.</summary>
    public class WolfgateCensus
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public string Title { get; set; } = null!;

        [Required]
        public string Description { get; set; } = "";

        /// <summary>The questions as JSON (see the Census module README).</summary>
        [Required]
        public string Questions { get; set; } = null!;

        /// <summary>"draft", "open" or "closed". One whose closes_at has passed counts as closed.</summary>
        [Required]
        public string State { get; set; } = "draft";

        public bool Anonymous { get; set; }

        [Required]
        public string CreatedBy { get; set; } = "";

        public DateTime CreatedAt { get; set; }

        /// <summary>When it first went open.</summary>
        public DateTime? OpenedAt { get; set; }

        /// <summary>When it closes by itself, or null.</summary>
        public DateTime? ClosesAt { get; set; }

        public DateTime? ClosedAt { get; set; }

        public List<WolfgateCensusResponse> Responses { get; set; } = null!;
    }

    /// <summary>One player's answers to a census.</summary>
    public class WolfgateCensusResponse
    {
        [Key]
        public int Id { get; set; }

        public int CensusId { get; set; }
        public WolfgateCensus Census { get; set; } = null!;

        public Guid PlayerUserId { get; set; }

        /// <summary>The answers as JSON, keyed by question id.</summary>
        [Required]
        public string Answers { get; set; } = null!;

        public DateTime CreatedAt { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(ShipCommand) START: a player's saved settings for a commanded ship of one vessel design
    public class WolfgateShipCommandPreset
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        [Required, MaxLength(64)]
        public string Vessel { get; set; } = "";

        [Required, MaxLength(32)]
        public string Name { get; set; } = "";

        /// <summary>The settings as JSON (WGShipPresetData).</summary>
        [Required]
        public string Data { get; set; } = "";

        public DateTime Saved { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(NanoChat) START: the NanoChat number a character keeps from round to round
    /// <summary>A character's NanoChat number.</summary>
    public class WolfgateNanoChatNumber
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
        public int ProfileId { get; set; }
        public Profile Profile { get; set; } = null!;

        public int Number { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(PowderToy) START: the shared gallery
    /// <summary>A Powder Toy creation in the shared gallery.</summary>
    public class WolfgatePowderCreation
    {
        [Key]
        public int Id { get; set; }

        public Guid AuthorUserId { get; set; }

        /// <summary>The author's username when they shared it.</summary>
        [Required, MaxLength(64)]
        public string AuthorName { get; set; } = null!;

        [Required, MaxLength(64)]
        public string Title { get; set; } = null!;

        [Required, MaxLength(256)]
        public string Description { get; set; } = null!;

        /// <summary>SHA-256 of the save, in lowercase hex.</summary>
        [Required, MaxLength(64)]
        public string Hash { get; set; } = null!;

        public int Particles { get; set; }

        [Required]
        public byte[] Save { get; set; } = null!;

        /// <summary>Red, green and blue bytes, deflated.</summary>
        [Required]
        public byte[] Thumbnail { get; set; } = null!;

        public DateTime CreatedAt { get; set; }

        /// <summary>Removed by a moderator: hidden, never sent and can't be shared again.</summary>
        public bool Removed { get; set; }

        public List<WolfgatePowderLike> Likes { get; set; } = null!;
    }

    /// <summary>A player's +1 on a creation.</summary>
    public class WolfgatePowderLike
    {
        public int CreationId { get; set; }

        public WolfgatePowderCreation Creation { get; set; } = null!;

        public Guid UserId { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(Paintings) START: paintings scanned into the art catalogue
    /// <summary>A painting in the art catalogue, stored once under the hash of its pixels.</summary>
    public class WolfgatePainting
    {
        [Key, MaxLength(64)]
        public string Hash { get; set; } = null!;

        public int Width { get; set; }

        public int Height { get; set; }

        /// <summary>Raw RGBA, row by row.</summary>
        [Required]
        public byte[] Pixels { get; set; } = null!;

        [Required, MaxLength(64)]
        public string Title { get; set; } = null!;

        /// <summary>The signature: a character name, or anonymous.</summary>
        [Required, MaxLength(64)]
        public string Artist { get; set; } = null!;

        /// <summary>The player who painted it, who may take it out of the catalogue.</summary>
        public Guid? AuthorUserId { get; set; }

        public Guid ScannedByUserId { get; set; }

        public DateTime CreatedAt { get; set; }

        /// <summary>Blocked by an admin: hidden, never sent and can't be scanned again.</summary>
        public bool Blocked { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(AdminObserver) START: an admin's saved observer presets, staff marker and kit
    /// <summary>An admin's observer settings.</summary>
    public class WolfgateAdminObserver
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        /// <summary>The settings as JSON (WGAdminObserverData).</summary>
        [Required]
        public string Data { get; set; } = "";

        public DateTime Saved { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(Mentors) START: the mentor roster and applications to join it
    /// <summary>A player on the mentor roster, kept after they leave it so its history stays.</summary>
    public class WolfgateMentor
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
        public Guid UserId { get; set; }

        /// <summary>"trainee", "mentor" or "senior".</summary>
        [Required, MaxLength(16)]
        public string Tier { get; set; } = "trainee";

        /// <summary>"active", "inactive" or "suspended" on the roster; "revoked" or "resigned" off it.</summary>
        [Required, MaxLength(16)]
        public string State { get; set; } = "active";

        /// <summary>How they were granted: "auto", "staff" or "panel".</summary>
        [Required, MaxLength(16)]
        public string Source { get; set; } = "staff";

        public DateTime GrantedAt { get; set; }

        /// <summary>The staff member or Senior who granted it; null for an automatic grant.</summary>
        public Guid? GrantedBy { get; set; }

        public DateTime LastActiveAt { get; set; }

        public DateTime? PromotedAt { get; set; }

        /// <summary>Changes as a JSON list of entries with when, who, what and why.</summary>
        [Required]
        public string History { get; set; } = "[]";

        [Required]
        public string StaffNotes { get; set; } = "";
    }

    /// <summary>A player's application to become a mentor.</summary>
    public class WolfgateMentorApplication
    {
        [Key]
        public int Id { get; set; }

        public Guid UserId { get; set; }

        public DateTime CreatedAt { get; set; }

        /// <summary>Overall playtime when they applied.</summary>
        public int PlaytimeMinutes { get; set; }

        /// <summary>The form's answers as JSON, keyed by question id (Census format).</summary>
        [Required]
        public string Answers { get; set; } = "{}";

        /// <summary>The record check at apply time as JSON: bans, notes and why it was or wasn't spotless.</summary>
        [Required]
        public string RecordSummary { get; set; } = "{}";

        /// <summary>"pending", "approved", "auto_approved", "denied" or "withdrawn".</summary>
        [Required, MaxLength(16)]
        public string State { get; set; } = "pending";

        public Guid? ReviewedBy { get; set; }

        public DateTime? ReviewedAt { get; set; }

        /// <summary>The reason given with a denial, shown to the player.</summary>
        public string? Reason { get; set; }

        /// <summary>When they may apply again after a denial.</summary>
        public DateTime? ReapplyAfter { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(MentorHelp) START: Mentor Help tickets, their messages and the canned answers
    /// <summary>A Mentor Help ticket: one player's question and how it ended.</summary>
    public class WolfgateMentorTicket
    {
        [Key]
        public int Id { get; set; }

        public int? ServerId { get; set; }

        public int? RoundId { get; set; }

        public Guid PlayerUserId { get; set; }

        /// <summary>The name mentors saw: the character played, or the one selected in the lobby.</summary>
        [Required, MaxLength(64)]
        public string CharacterName { get; set; } = "";

        [MaxLength(16)]
        public string? Topic { get; set; }

        /// <summary>Marked as about a secret role, so only mentors out of the round saw it.</summary>
        public bool SecretRole { get; set; }

        public bool Newbie { get; set; }

        /// <summary>Opened by staff from an ahelp rather than by the player.</summary>
        public bool FromAhelp { get; set; }

        public DateTime OpenedAt { get; set; }

        public DateTime? FirstAnswerAt { get; set; }

        /// <summary>The mentor holding the claim; at close, the one credited with the resolve.</summary>
        public Guid? ClaimedBy { get; set; }

        public DateTime? ClosedAt { get; set; }

        /// <summary>"resolved", "player", "idle", "round_end", "escalated" or "fallback".</summary>
        [MaxLength(16)]
        public string? CloseReason { get; set; }

        /// <summary>1 for thumbs up, -1 for down, null when not rated.</summary>
        public int? Rating { get; set; }

        public string? RatingComment { get; set; }

        public List<WolfgateMentorTicketMessage> Messages { get; set; } = null!;
    }

    /// <summary>One line in a ticket. Its text is cleared after the retention window; the row stays for the numbers.</summary>
    public class WolfgateMentorTicketMessage
    {
        [Key]
        public int Id { get; set; }

        public int TicketId { get; set; }
        public WolfgateMentorTicket Ticket { get; set; } = null!;

        /// <summary>Null for system lines.</summary>
        public Guid? SenderUserId { get; set; }

        /// <summary>"player", "mentor", "staff", "system", or "note" for a take-over note only responders saw.</summary>
        [Required, MaxLength(16)]
        public string SenderRole { get; set; } = "player";

        [Required]
        public string Text { get; set; } = "";

        public DateTime SentAt { get; set; }
    }

    /// <summary>A canned answer mentors can insert, kept by Senior Mentors and staff.</summary>
    public class WolfgateMentorCanned
    {
        [Key]
        public int Id { get; set; }

        [Required, MaxLength(64)]
        public string Title { get; set; } = "";

        [Required]
        public string Text { get; set; } = "";

        /// <summary>The guidebook entry it links to, if any.</summary>
        [MaxLength(128)]
        public string? GuideEntry { get; set; }

        public Guid? UpdatedBy { get; set; }

        public DateTime UpdatedAt { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(AHelpTickets) START: an ahelp ticket and its transcript, kept for good
    /// <summary>One ahelp ticket: a player's issue from their first message until staff close it or the round ends.</summary>
    public class WolfgateAhelpTicket
    {
        /// <summary>The ticket number staff see.</summary>
        [Key]
        public int Id { get; set; }

        public int RoundId { get; set; }

        /// <summary>The game server it was opened on, since servers share the database.</summary>
        [Required, MaxLength(128)]
        public string ServerName { get; set; } = null!;

        public Guid PlayerUserId { get; set; }

        [Required, MaxLength(64)]
        public string PlayerName { get; set; } = null!;

        [MaxLength(128)]
        public string? CharacterName { get; set; }

        /// <summary>The AHelpCategory the player picked, by name.</summary>
        [Required, MaxLength(16)]
        public string Category { get; set; } = null!;

        /// <summary>The AHelpTicketState, by name.</summary>
        [Required, MaxLength(16)]
        public string State { get; set; } = null!;

        public Guid? AssigneeUserId { get; set; }

        [MaxLength(64)]
        public string? AssigneeName { get; set; }

        public DateTime OpenedAt { get; set; }

        public DateTime? ClaimedAt { get; set; }

        /// <summary>When staff first answered the player where the player could see it.</summary>
        public DateTime? FirstReplyAt { get; set; }

        public DateTime? ClosedAt { get; set; }

        [MaxLength(64)]
        public string? ClosedBy { get; set; }

        /// <summary>The macros staff used on it, comma separated, for counting.</summary>
        [MaxLength(512)]
        public string? Macros { get; set; }

        public List<WolfgateAhelpMessage> Messages { get; set; } = null!;
    }

    /// <summary>One line of an ahelp ticket.</summary>
    public class WolfgateAhelpMessage
    {
        [Key]
        public long Id { get; set; }

        public int TicketId { get; set; }

        public WolfgateAhelpTicket Ticket { get; set; } = null!;

        public DateTime SentAt { get; set; }

        /// <summary>Who wrote it; null for Discord replies and system lines.</summary>
        public Guid? AuthorUserId { get; set; }

        [Required, MaxLength(64)]
        public string AuthorName { get; set; } = null!;

        /// <summary>"player", "staff", "discord" or "system".</summary>
        [Required, MaxLength(16)]
        public string Source { get; set; } = null!;

        /// <summary>Hidden from the player: a staff note.</summary>
        public bool AdminOnly { get; set; }

        [Required]
        public string Text { get; set; } = null!;
    }
    // WOLFGATE END

    // WOLFGATE(LogInvestigator) START: where each player was every few seconds, pruned with the admin logs
    /// <summary>Where a player's body was at one moment, for working out who was near an event.</summary>
    public class WolfgatePlayerPosition
    {
        [Key]
        public long Id { get; set; }

        public int RoundId { get; set; }

        public DateTime SampledAt { get; set; }

        public Guid PlayerUserId { get; set; }

        /// <summary>The body's entity id, as admin logs write ids.</summary>
        public int EntityId { get; set; }

        /// <summary>The body's name, as admin logs show it.</summary>
        [MaxLength(128)]
        public string? EntityName { get; set; }

        public int MapId { get; set; }

        /// <summary>The grid's entity id, or null off grid.</summary>
        public int? GridId { get; set; }

        /// <summary>World position.</summary>
        public float X { get; set; }

        public float Y { get; set; }

        public bool Alive { get; set; }
    }
    // WOLFGATE END

    // WOLFGATE(Guidebook) START: players' guidebook settings, page totals, visits, ratings, page reports and suggested edits
    /// <summary>A player's guidebook settings: favourites, recent pages, pages read and the edit licence they agreed to.</summary>
    public class WolfgateGuidebookPlayer
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        /// <summary>The settings as JSON, written by the game.</summary>
        [Required]
        public string Data { get; set; } = "";

        public DateTime Saved { get; set; }
    }

    /// <summary>One guidebook page's totals for one UTC day.</summary>
    public class WolfgateGuidebookPageStat
    {
        [Key]
        public int Id { get; set; }

        /// <summary>Midnight UTC of the day counted.</summary>
        public DateTime Day { get; set; }

        /// <summary>The guide entry ID.</summary>
        [Required, MaxLength(128)]
        public string Page { get; set; } = "";

        public int Views { get; set; }

        public int UniquePlayers { get; set; }

        /// <summary>Time spent reading the page, summed over players.</summary>
        public long Seconds { get; set; }
    }

    /// <summary>How often a search that found nothing was made on one UTC day.</summary>
    public class WolfgateGuidebookSearchMiss
    {
        [Key]
        public int Id { get; set; }

        /// <summary>Midnight UTC of the day counted.</summary>
        public DateTime Day { get; set; }

        [Required, MaxLength(64)]
        public string Term { get; set; } = "";

        public int Count { get; set; }
    }

    /// <summary>A player's vote on whether a guidebook page helped, replaced when they vote again.</summary>
    public class WolfgateGuidebookRating
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        /// <summary>The guide entry ID.</summary>
        [Required, MaxLength(128)]
        public string Page { get; set; } = "";

        /// <summary>The hash of the page text voted on, 16 hex digits; a vote on an older text no longer counts.</summary>
        [Required, MaxLength(16)]
        public string PageHash { get; set; } = "";

        public bool Helpful { get; set; }

        /// <summary>"outdated", "unclear", "missing" or "wrong" for an unhelpful vote that gave one, otherwise null.</summary>
        [MaxLength(32)]
        public string? Reason { get; set; }

        public DateTime Time { get; set; }
    }

    /// <summary>A player's suggested edit to a guidebook page, with its review.</summary>
    public class WolfgateGuidebookRevision
    {
        [Key]
        public int Id { get; set; }

        /// <summary>The guide entry ID.</summary>
        [Required, MaxLength(128)]
        public string Page { get; set; } = "";

        public Guid AuthorUserId { get; set; }

        /// <summary>The author's account name when they sent it.</summary>
        [Required, MaxLength(64)]
        public string AuthorName { get; set; } = "";

        /// <summary>The hash of the page text the edit started from.</summary>
        [Required, MaxLength(64)]
        public string BaseHash { get; set; } = "";

        /// <summary>The whole new page markup.</summary>
        [Required]
        public string Text { get; set; } = "";

        [Required, MaxLength(256)]
        public string Summary { get; set; } = "";

        /// <summary>"pending", "approved", "rejected", "superseded", "stale" or "merged".</summary>
        [Required, MaxLength(16)]
        public string Status { get; set; } = "pending";

        public Guid? ReviewerUserId { get; set; }

        [MaxLength(64)]
        public string? ReviewerName { get; set; }

        /// <summary>What the reviewer wrote to the author.</summary>
        [MaxLength(512)]
        public string? ReviewNote { get; set; }

        public DateTime Created { get; set; }

        public DateTime? Reviewed { get; set; }

        /// <summary>True for the one revision of its page served to clients in place of the shipped text.</summary>
        public bool Live { get; set; }
    }

    /// <summary>One look at a guidebook page by one player, deleted after the days the server keeps them.</summary>
    public class WolfgateGuidebookVisit
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        /// <summary>The guide entry ID.</summary>
        [Required, MaxLength(128)]
        public string Page { get; set; } = "";

        /// <summary>When the page was opened, UTC.</summary>
        public DateTime Opened { get; set; }

        /// <summary>How long the page stayed open, capped at ten minutes.</summary>
        public int Seconds { get; set; }
    }

    /// <summary>A player's report of a problem with a guidebook page, with how staff handled it.</summary>
    public class WolfgateGuidebookReport
    {
        [Key]
        public int Id { get; set; }

        public Guid PlayerUserId { get; set; }

        /// <summary>The guide entry ID.</summary>
        [Required, MaxLength(128)]
        public string Page { get; set; } = "";

        /// <summary>The slug of the section the report is about, or null for the whole page.</summary>
        [MaxLength(128)]
        public string? Heading { get; set; }

        /// <summary>The hash of the page text the player read, 16 hex digits.</summary>
        [Required, MaxLength(16)]
        public string PageHash { get; set; } = "";

        [Required, MaxLength(1000)]
        public string Text { get; set; } = "";

        /// <summary>"open", "resolved" or "dismissed".</summary>
        [Required, MaxLength(16)]
        public string Status { get; set; } = "open";

        public DateTime Created { get; set; }

        public Guid? HandledByUserId { get; set; }

        [MaxLength(64)]
        public string? HandledByName { get; set; }

        public DateTime? HandledAt { get; set; }

        /// <summary>What staff wrote back to the player.</summary>
        [MaxLength(1000)]
        public string? Reply { get; set; }

        /// <summary>Whether the player has seen and dismissed the reply.</summary>
        public bool ReplySeen { get; set; }
    }
    // WOLFGATE END
}
