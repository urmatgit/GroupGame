using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroupGame.Infrastructure.Persistence.Configurations;

/// <summary>Games, recurring templates, participation, attendance and the immutable game history.</summary>
public sealed class GameConfiguration : IEntityTypeConfiguration<Game>
{
    public void Configure(EntityTypeBuilder<Game> builder)
    {
        builder.ToAuditableTable("Games", table =>
        {
            table.HasCheckConstraint("CK_Games_MaxPlayers_Positive", "\"MaxPlayers\" > 0");
            table.HasCheckConstraint("CK_Games_MaxPlayersPerBooking_Positive", "\"MaxPlayersPerBooking\" >= 1 AND \"MaxPlayersPerBooking\" <= 20");
            table.HasCheckConstraint("CK_Games_MinParticipants_Range", "\"MinParticipants\" >= 0 AND \"MinParticipants\" <= \"MaxPlayers\"");
            table.HasCheckConstraint("CK_Games_PriceAmount_NonNegative", "\"PriceAmount\" >= 0");
            table.HasCheckConstraint("CK_Games_Period", "\"EndDateTimeUtc\" > \"StartDateTimeUtc\"");
        });

        builder.Property(game => game.Name).RequiredText(200);
        builder.Property(game => game.CustomAddress).OptionalText(300);
        builder.Property(game => game.StartDateTimeUtc).IsRequired();
        builder.Property(game => game.EndDateTimeUtc).IsRequired();
        builder.Property(game => game.TimeZoneId).RequiredText(64).HasDefaultValue("UTC");
        builder.Property(game => game.PriceAmount).Money();
        builder.Property(game => game.Currency).Currency();
        builder.Property(game => game.Description).OptionalText(2000);
        builder.Property(game => game.Rules).OptionalText(2000);
        builder.Property(game => game.CoverImageUrl).OptionalText(512);
        builder.Property(game => game.Format).EnumAsString();
        builder.Property(game => game.TeamsJson).HasColumnType("jsonb");
        builder.Property(game => game.Visibility).EnumAsString();
        builder.Property(game => game.Status).EnumAsString();
        builder.Property(game => game.CancelReason).OptionalText(500);

        builder.HasOne(game => game.Organizer)
            .WithMany()
            .HasForeignKey(game => game.OrganizerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(game => game.Sport)
            .WithMany()
            .HasForeignKey(game => game.SportId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(game => game.Venue)
            .WithMany()
            .HasForeignKey(game => game.VenueId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(game => game.Level)
            .WithMany()
            .HasForeignKey(game => game.LevelId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(game => game.City)
            .WithMany()
            .HasForeignKey(game => game.CityId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(game => game.Template)
            .WithMany(template => template.Games)
            .HasForeignKey(game => game.TemplateId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(game => game.Photos)
            .WithOne(photo => photo.Game)
            .HasForeignKey(photo => photo.GameId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(game => game.CancelledByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(game => game.StartDateTimeUtc).HasDatabaseName("IX_Games_StartDateTimeUtc");
        builder.HasIndex(game => game.Status).HasDatabaseName("IX_Games_Status");
        builder.HasIndex(game => new { game.StartDateTimeUtc, game.Status }).HasDatabaseName("IX_Games_StartDateTimeUtc_Status");
        // Catalog search: upcoming public games of a city filtered by sport.
        builder.HasIndex(game => new { game.CityId, game.SportId, game.StartDateTimeUtc })
            .HasDatabaseName("IX_Games_CityId_SportId_StartDateTimeUtc");
        builder.HasIndex(game => game.OrganizerId).HasDatabaseName("IX_Games_OrganizerId");
        builder.HasIndex(game => game.SportId).HasDatabaseName("IX_Games_SportId");
        builder.HasIndex(game => game.VenueId).HasDatabaseName("IX_Games_VenueId");
        builder.HasIndex(game => game.LevelId).HasDatabaseName("IX_Games_LevelId");
        builder.HasIndex(game => game.CityId).HasDatabaseName("IX_Games_CityId");
        builder.HasIndex(game => game.TemplateId).HasDatabaseName("IX_Games_TemplateId");

        // Idempotent template generation: one game per template slot, regular games are unaffected.
        builder.HasIndex(game => new { game.TemplateId, game.StartDateTimeUtc })
            .IsUnique()
            .HasFilter("\"TemplateId\" IS NOT NULL")
            .HasDatabaseName("UX_Games_TemplateId_StartDateTimeUtc");
    }
}

public sealed class GamePhotoConfiguration : IEntityTypeConfiguration<GamePhoto>
{
    public void Configure(EntityTypeBuilder<GamePhoto> builder)
    {
        builder.ToTable("GamePhotos");
        builder.Property(photo => photo.Url).RequiredText(512);
        builder.HasIndex(photo => new { photo.GameId, photo.SortOrder })
            .HasDatabaseName("IX_GamePhotos_GameId_SortOrder");
    }
}

public sealed class GameTemplateConfiguration : IEntityTypeConfiguration<GameTemplate>
{
    public void Configure(EntityTypeBuilder<GameTemplate> builder)
    {
        builder.ToAuditableTable("GameTemplates", table =>
        {
            table.HasCheckConstraint("CK_GameTemplates_MaxPlayers_Positive", "\"MaxPlayers\" > 0");
            table.HasCheckConstraint("CK_GameTemplates_PriceAmount_NonNegative", "\"PriceAmount\" >= 0");
            table.HasCheckConstraint("CK_GameTemplates_DurationMinutes_Positive", "\"DurationMinutes\" > 0");
        });

        builder.Property(template => template.Name).RequiredText(200);
        builder.Property(template => template.Description).OptionalText(2000);
        builder.Property(template => template.Rules).OptionalText(2000);
        builder.Property(template => template.CustomAddress).OptionalText(300);
        // TimeOnly/DateOnly are mapped by Npgsql to native PostgreSQL time/date columns.
        builder.Property(template => template.StartTimeLocal).IsRequired();
        builder.Property(template => template.Recurrence).EnumAsString();
        builder.Property(template => template.StartDate).IsRequired();
        builder.Property(template => template.TimeZoneId).RequiredText(64).HasDefaultValue("Europe/Moscow");
        builder.Property(template => template.PriceAmount).Money();
        builder.Property(template => template.Currency).Currency();
        builder.Property(template => template.Visibility).EnumAsString();
        builder.Property(template => template.Status).EnumAsString();

        builder.HasOne(template => template.Organizer)
            .WithMany()
            .HasForeignKey(template => template.OrganizerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(template => template.Sport)
            .WithMany()
            .HasForeignKey(template => template.SportId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(template => template.Venue)
            .WithMany()
            .HasForeignKey(template => template.VenueId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(template => template.Level)
            .WithMany()
            .HasForeignKey(template => template.LevelId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(template => template.City)
            .WithMany()
            .HasForeignKey(template => template.CityId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(template => template.OrganizerId).HasDatabaseName("IX_GameTemplates_OrganizerId");
        builder.HasIndex(template => template.SportId).HasDatabaseName("IX_GameTemplates_SportId");
        builder.HasIndex(template => template.VenueId).HasDatabaseName("IX_GameTemplates_VenueId");
        builder.HasIndex(template => template.LevelId).HasDatabaseName("IX_GameTemplates_LevelId");
        builder.HasIndex(template => template.CityId).HasDatabaseName("IX_GameTemplates_CityId");
        builder.HasIndex(template => new { template.Status, template.StartDate })
            .HasDatabaseName("IX_GameTemplates_Status_StartDate");
    }
}

public sealed class GameParticipantConfiguration : IEntityTypeConfiguration<GameParticipant>
{
    public void Configure(EntityTypeBuilder<GameParticipant> builder)
    {
        builder.ToAuditableTable("GameParticipants", table =>
            table.HasCheckConstraint("CK_GameParticipants_QueuePosition_Positive",
                "\"QueuePosition\" IS NULL OR \"QueuePosition\" >= 1"));

        builder.Property(participant => participant.Status).EnumAsString();
        builder.Property(participant => participant.GuestCount).HasDefaultValue(0);
        builder.Property(participant => participant.JoinedAt).IsRequired();
        builder.Property(participant => participant.CancellationReason).OptionalText(500);

        builder.HasOne(participant => participant.Game)
            .WithMany(game => game.Participants)
            .HasForeignKey(participant => participant.GameId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(participant => participant.User)
            .WithMany()
            .HasForeignKey(participant => participant.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(participant => participant.CancelledByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Idempotent join: a user has exactly one participation row per game (reactivated on re-join).
        builder.HasIndex(participant => new { participant.GameId, participant.UserId })
            .IsUnique()
            .HasDatabaseName("UX_GameParticipants_GameId_UserId");
        // FIFO waitlist ordering and "main list" lookups.
        builder.HasIndex(participant => new { participant.GameId, participant.Status, participant.QueuePosition })
            .HasDatabaseName("IX_GameParticipants_GameId_Status_QueuePosition");
        builder.HasIndex(participant => participant.UserId).HasDatabaseName("IX_GameParticipants_UserId");
        builder.HasIndex(participant => new { participant.UserId, participant.Status })
            .HasDatabaseName("IX_GameParticipants_UserId_Status");
        builder.HasIndex(participant => participant.CancelledByUserId)
            .HasDatabaseName("IX_GameParticipants_CancelledByUserId");
    }
}

public sealed class GameParticipantHistoryConfiguration : IEntityTypeConfiguration<GameParticipantHistory>
{
    public void Configure(EntityTypeBuilder<GameParticipantHistory> builder)
    {
        builder.ToEntityTable("GameParticipantHistory");

        builder.Property(history => history.FromStatus).NullableEnumAsString();
        builder.Property(history => history.ToStatus).EnumAsString();
        builder.Property(history => history.Reason).OptionalText(500);
        builder.Property(history => history.CreatedAt).IsRequired();

        builder.HasOne(history => history.Game)
            .WithMany()
            .HasForeignKey(history => history.GameId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(history => history.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(history => history.ChangedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(history => new { history.GameId, history.CreatedAt })
            .HasDatabaseName("IX_GameParticipantHistory_GameId_CreatedAt");
        builder.HasIndex(history => history.UserId).HasDatabaseName("IX_GameParticipantHistory_UserId");
        builder.HasIndex(history => history.ChangedByUserId).HasDatabaseName("IX_GameParticipantHistory_ChangedByUserId");
    }
}

public sealed class GameAttendanceConfiguration : IEntityTypeConfiguration<GameAttendance>
{
    public void Configure(EntityTypeBuilder<GameAttendance> builder)
    {
        builder.ToEntityTable("GameAttendance");

        builder.Property(attendance => attendance.Status).EnumAsString();
        builder.Property(attendance => attendance.IsPaid).HasDefaultValue(true);
        builder.Property(attendance => attendance.Comment).OptionalText(500);
        builder.Property(attendance => attendance.MarkedAt).IsRequired();

        builder.HasOne(attendance => attendance.Game)
            .WithMany(game => game.Attendance)
            .HasForeignKey(attendance => attendance.GameId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attendance => attendance.User)
            .WithMany()
            .HasForeignKey(attendance => attendance.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(attendance => attendance.MarkedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Idempotent attendance marking: one record per participant per game, updated in place.
        builder.HasIndex(attendance => new { attendance.GameId, attendance.UserId })
            .IsUnique()
            .HasDatabaseName("UX_GameAttendance_GameId_UserId");
        builder.HasIndex(attendance => attendance.UserId).HasDatabaseName("IX_GameAttendance_UserId");
        builder.HasIndex(attendance => attendance.MarkedByUserId).HasDatabaseName("IX_GameAttendance_MarkedByUserId");
    }
}

public sealed class GameHistoryConfiguration : IEntityTypeConfiguration<GameHistory>
{
    public void Configure(EntityTypeBuilder<GameHistory> builder)
    {
        builder.ToEntityTable("GameHistory");

        builder.Property(history => history.ChangeType).EnumAsString();
        builder.Property(history => history.Description).RequiredText(1000);
        builder.Property(history => history.OldValuesJson).Jsonb();
        builder.Property(history => history.NewValuesJson).Jsonb();
        builder.Property(history => history.CreatedAt).IsRequired();

        builder.HasOne(history => history.Game)
            .WithMany(game => game.History)
            .HasForeignKey(history => history.GameId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(history => history.ChangedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(history => new { history.GameId, history.CreatedAt })
            .HasDatabaseName("IX_GameHistory_GameId_CreatedAt");
        builder.HasIndex(history => history.ChangedByUserId).HasDatabaseName("IX_GameHistory_ChangedByUserId");
    }
}
