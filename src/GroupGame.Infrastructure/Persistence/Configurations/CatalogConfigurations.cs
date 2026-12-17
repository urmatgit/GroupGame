using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroupGame.Infrastructure.Persistence.Configurations;

/// <summary>Cities, sports, levels, venues and the user-to-sport profile table.</summary>
public sealed class CityConfiguration : IEntityTypeConfiguration<City>
{
    public void Configure(EntityTypeBuilder<City> builder)
    {
        builder.ToAuditableTable("Cities");

        builder.Property(city => city.Name).RequiredText(128);
        builder.Property(city => city.Region).OptionalText(128);
        builder.Property(city => city.Latitude);
        builder.Property(city => city.Longitude);

        builder.HasIndex(city => city.Name).HasDatabaseName("IX_Cities_Name");
        builder.HasIndex(city => city.IsActive).HasDatabaseName("IX_Cities_IsActive");
    }
}

public sealed class SportConfiguration : IEntityTypeConfiguration<Sport>
{
    public void Configure(EntityTypeBuilder<Sport> builder)
    {
        builder.ToAuditableTable("Sports");

        builder.Property(sport => sport.Code).RequiredText(64);
        builder.Property(sport => sport.Name).RequiredText(128);
        builder.Property(sport => sport.Description).OptionalText(1000);
        builder.Property(sport => sport.IconName).OptionalText(64);

        // The code is the stable machine identifier used by clients, seeds and entitlements.
        builder.HasIndex(sport => sport.Code).IsUnique().HasDatabaseName("UX_Sports_Code");
        builder.HasIndex(sport => new { sport.IsActive, sport.SortOrder }).HasDatabaseName("IX_Sports_IsActive_SortOrder");
    }
}

public sealed class SportLevelConfiguration : IEntityTypeConfiguration<SportLevel>
{
    public void Configure(EntityTypeBuilder<SportLevel> builder)
    {
        builder.ToAuditableTable("SportLevels");

        builder.Property(level => level.Name).RequiredText(128);
        builder.Property(level => level.Description).OptionalText(1000);

        builder.HasOne(level => level.Sport)
            .WithMany(sport => sport.Levels)
            .HasForeignKey(level => level.SportId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(level => new { level.SportId, level.SortOrder }).HasDatabaseName("IX_SportLevels_SportId_SortOrder");
        builder.HasIndex(level => level.IsActive).HasDatabaseName("IX_SportLevels_IsActive");
    }
}

public sealed class VenueConfiguration : IEntityTypeConfiguration<Venue>
{
    public void Configure(EntityTypeBuilder<Venue> builder)
    {
        builder.ToAuditableTable("Venues");

        builder.Property(venue => venue.Name).RequiredText(200);
        builder.Property(venue => venue.Address).RequiredText(300);
        builder.Property(venue => venue.Latitude);
        builder.Property(venue => venue.Longitude);
        builder.Property(venue => venue.Description).OptionalText(1000);
        builder.Property(venue => venue.ContactInfo).OptionalText(300);
        builder.Property(venue => venue.RentalCost).HasPrecision(12, 2).HasDefaultValue(0m);

        // null — общая площадка платформы; иначе личный зал организатора (виден только владельцу).
        builder.Property(venue => venue.OwnerUserId);
        builder.HasOne(venue => venue.Owner)
            .WithMany()
            .HasForeignKey(venue => venue.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(venue => venue.OwnerUserId).HasDatabaseName("IX_Venues_OwnerUserId");

        builder.HasOne(venue => venue.City)
            .WithMany(city => city.Venues)
            .HasForeignKey(venue => venue.CityId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(venue => venue.CityId).HasDatabaseName("IX_Venues_CityId");
        builder.HasIndex(venue => new { venue.CityId, venue.IsActive }).HasDatabaseName("IX_Venues_CityId_IsActive");
        builder.HasIndex(venue => venue.Name).HasDatabaseName("IX_Venues_Name");
    }
}

public sealed class UserSportConfiguration : IEntityTypeConfiguration<UserSport>
{
    public void Configure(EntityTypeBuilder<UserSport> builder)
    {
        builder.ToEntityTable("UserSports");

        builder.Property(userSport => userSport.CreatedAt).IsRequired();

        builder.HasOne(userSport => userSport.User)
            .WithMany(user => user.Sports)
            .HasForeignKey(userSport => userSport.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(userSport => userSport.Sport)
            .WithMany()
            .HasForeignKey(userSport => userSport.SportId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(userSport => userSport.Level)
            .WithMany()
            .HasForeignKey(userSport => userSport.LevelId)
            .OnDelete(DeleteBehavior.Restrict);

        // A user plays a given sport once; the optional level is updated in place.
        builder.HasIndex(userSport => new { userSport.UserId, userSport.SportId })
            .IsUnique()
            .HasDatabaseName("UX_UserSports_UserId_SportId");
        builder.HasIndex(userSport => userSport.SportId).HasDatabaseName("IX_UserSports_SportId");
        builder.HasIndex(userSport => userSport.LevelId).HasDatabaseName("IX_UserSports_LevelId");
    }
}
