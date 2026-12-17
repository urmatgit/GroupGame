using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroupGame.Infrastructure.Persistence.Configurations;

/// <summary>Ratings, reviews, personal blacklist, complaints, moderation actions and the audit trail.</summary>
public sealed class RatingConfiguration : IEntityTypeConfiguration<Rating>
{
    public void Configure(EntityTypeBuilder<Rating> builder)
    {
        builder.ToEntityTable("Ratings", table =>
            table.HasCheckConstraint("CK_Ratings_Score_Range", "\"Score\" BETWEEN 1 AND 5"));

        builder.Property(rating => rating.CreatedAt).IsRequired();

        builder.HasOne(rating => rating.Game)
            .WithMany()
            .HasForeignKey(rating => rating.GameId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(rating => rating.FromUser)
            .WithMany()
            .HasForeignKey(rating => rating.FromUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(rating => rating.ToUser)
            .WithMany()
            .HasForeignKey(rating => rating.ToUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // One directed score per participant pair per game: no duplicates, anti-retaliation window.
        builder.HasIndex(rating => new { rating.GameId, rating.FromUserId, rating.ToUserId })
            .IsUnique()
            .HasDatabaseName("UX_Ratings_GameId_FromUserId_ToUserId");
        builder.HasIndex(rating => rating.FromUserId).HasDatabaseName("IX_Ratings_FromUserId");
        builder.HasIndex(rating => rating.ToUserId).HasDatabaseName("IX_Ratings_ToUserId");
        builder.HasIndex(rating => new { rating.ToUserId, rating.IsVisible, rating.CreatedAt })
            .HasDatabaseName("IX_Ratings_ToUserId_IsVisible_CreatedAt");
    }
}

public sealed class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> builder)
    {
        builder.ToEntityTable("Reviews");

        builder.Property(review => review.Text).RequiredText(2000);
        builder.Property(review => review.ModerationNote).OptionalText(1000);
        builder.Property(review => review.CreatedAt).IsRequired();

        // A review is an optional 1:1 attachment to a rating; deleting the rating removes it.
        builder.HasOne(review => review.Rating)
            .WithOne(rating => rating.Review)
            .HasForeignKey<Review>(review => review.RatingId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(review => review.ModeratedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(review => new { review.IsHidden, review.CreatedAt })
            .HasDatabaseName("IX_Reviews_IsHidden_CreatedAt");
        builder.HasIndex(review => review.ModeratedByUserId).HasDatabaseName("IX_Reviews_ModeratedByUserId");
    }
}

public sealed class BlacklistEntryConfiguration : IEntityTypeConfiguration<BlacklistEntry>
{
    public void Configure(EntityTypeBuilder<BlacklistEntry> builder)
    {
        builder.ToEntityTable("BlacklistEntries", table =>
            table.HasCheckConstraint("CK_BlacklistEntries_DifferentUsers", "\"OwnerUserId\" <> \"BlockedUserId\""));

        builder.Property(entry => entry.Reason).OptionalText(500);
        builder.Property(entry => entry.CreatedAt).IsRequired();

        builder.HasOne(entry => entry.OwnerUser)
            .WithMany()
            .HasForeignKey(entry => entry.OwnerUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(entry => entry.BlockedUser)
            .WithMany()
            .HasForeignKey(entry => entry.BlockedUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(entry => new { entry.OwnerUserId, entry.BlockedUserId })
            .IsUnique()
            .HasDatabaseName("UX_BlacklistEntries_OwnerUserId_BlockedUserId");
        builder.HasIndex(entry => entry.BlockedUserId).HasDatabaseName("IX_BlacklistEntries_BlockedUserId");
        builder.HasIndex(entry => entry.CreatedAt).HasDatabaseName("IX_BlacklistEntries_CreatedAt");
    }
}

public sealed class ComplaintConfiguration : IEntityTypeConfiguration<Complaint>
{
    public void Configure(EntityTypeBuilder<Complaint> builder)
    {
        builder.ToAuditableTable("Complaints");

        builder.Property(complaint => complaint.TargetType).EnumAsString();
        builder.Property(complaint => complaint.Category).EnumAsString();
        builder.Property(complaint => complaint.Description).RequiredText(4000);
        builder.Property(complaint => complaint.Status).EnumAsString();
        builder.Property(complaint => complaint.Resolution).EnumAsString();
        builder.Property(complaint => complaint.ResolutionNote).OptionalText(2000);

        builder.HasOne(complaint => complaint.ReporterUser)
            .WithMany()
            .HasForeignKey(complaint => complaint.ReporterUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(complaint => complaint.TargetUser)
            .WithMany()
            .HasForeignKey(complaint => complaint.TargetUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(complaint => complaint.TargetGame)
            .WithMany()
            .HasForeignKey(complaint => complaint.TargetGameId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(complaint => complaint.ResolvedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(complaint => new { complaint.Status, complaint.CreatedAt })
            .HasDatabaseName("IX_Complaints_Status_CreatedAt");
        builder.HasIndex(complaint => complaint.ReporterUserId).HasDatabaseName("IX_Complaints_ReporterUserId");
        builder.HasIndex(complaint => complaint.TargetUserId).HasDatabaseName("IX_Complaints_TargetUserId");
        builder.HasIndex(complaint => complaint.TargetGameId).HasDatabaseName("IX_Complaints_TargetGameId");
        builder.HasIndex(complaint => complaint.ResolvedByUserId).HasDatabaseName("IX_Complaints_ResolvedByUserId");
    }
}

public sealed class ModerationActionConfiguration : IEntityTypeConfiguration<ModerationAction>
{
    public void Configure(EntityTypeBuilder<ModerationAction> builder)
    {
        builder.ToEntityTable("ModerationActions");

        builder.Property(action => action.Type).EnumAsString();
        builder.Property(action => action.Reason).RequiredText(2000);
        builder.Property(action => action.StartsAt).IsRequired();
        builder.Property(action => action.CreatedAt).IsRequired();

        builder.HasOne(action => action.User)
            .WithMany()
            .HasForeignKey(action => action.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Complaint>()
            .WithMany()
            .HasForeignKey(action => action.ComplaintId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(action => action.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(action => new { action.UserId, action.IsActive })
            .HasDatabaseName("IX_ModerationActions_UserId_IsActive");
        builder.HasIndex(action => action.ComplaintId).HasDatabaseName("IX_ModerationActions_ComplaintId");
        builder.HasIndex(action => action.CreatedByUserId).HasDatabaseName("IX_ModerationActions_CreatedByUserId");
        builder.HasIndex(action => action.CreatedAt).HasDatabaseName("IX_ModerationActions_CreatedAt");
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToEntityTable("AuditLogs");

        builder.Property(log => log.ActorRole).RequiredText(64).HasDefaultValue("System");
        builder.Property(log => log.Action).RequiredText(128);
        builder.Property(log => log.EntityType).RequiredText(64);
        builder.Property(log => log.DetailsJson).Jsonb();
        builder.Property(log => log.IpAddress).OptionalText(64);
        builder.Property(log => log.CreatedAt).IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(log => log.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(log => log.CreatedAt).HasDatabaseName("IX_AuditLogs_CreatedAt");
        builder.HasIndex(log => new { log.EntityType, log.EntityId })
            .HasDatabaseName("IX_AuditLogs_EntityType_EntityId");
        builder.HasIndex(log => log.ActorUserId).HasDatabaseName("IX_AuditLogs_ActorUserId");
        builder.HasIndex(log => new { log.Action, log.CreatedAt }).HasDatabaseName("IX_AuditLogs_Action_CreatedAt");
    }
}
