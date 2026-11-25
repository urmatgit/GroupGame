using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroupGame.Infrastructure.Persistence.Configurations;

/// <summary>In-app/push notifications, per-user preferences, system settings and device push tokens.</summary>
public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToEntityTable("Notifications", table =>
            table.HasCheckConstraint("CK_Notifications_PushAttempts_NonNegative", "\"PushAttempts\" >= 0"));

        builder.Property(notification => notification.Type).EnumAsString();
        builder.Property(notification => notification.Title).RequiredText(200);
        builder.Property(notification => notification.Message).RequiredText(2000);
        builder.Property(notification => notification.CreatedAt).IsRequired();
        // Optional JSON payload for deep links, e.g. {"gameId":"..."}; native jsonb for filtering later.
        builder.Property(notification => notification.DataJson).Jsonb();
        builder.Property(notification => notification.PushError).OptionalText(1000);

        builder.HasOne(notification => notification.User)
            .WithMany()
            .HasForeignKey(notification => notification.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Notification centre: newest first, unread counter, per-type filters.
        builder.HasIndex(notification => new { notification.UserId, notification.IsRead, notification.CreatedAt })
            .HasDatabaseName("IX_Notifications_UserId_IsRead_CreatedAt");
        builder.HasIndex(notification => new { notification.UserId, notification.CreatedAt })
            .HasDatabaseName("IX_Notifications_UserId_CreatedAt");
        builder.HasIndex(notification => new { notification.UserId, notification.Type })
            .HasDatabaseName("IX_Notifications_UserId_Type");
        // Push worker retry scan.
        builder.HasIndex(notification => notification.PushNextAttemptAt)
            .HasDatabaseName("IX_Notifications_PushNextAttemptAt");
    }
}

public sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToEntityTable("NotificationPreferences");

        builder.Property(preference => preference.Type).EnumAsString();
        builder.Property(preference => preference.Channel).EnumAsString();
        builder.Property(preference => preference.UpdatedAt).IsRequired();

        builder.HasOne(preference => preference.User)
            .WithMany()
            .HasForeignKey(preference => preference.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Exactly one toggle per user, notification type and delivery channel.
        builder.HasIndex(preference => new { preference.UserId, preference.Type, preference.Channel })
            .IsUnique()
            .HasDatabaseName("UX_NotificationPreferences_UserId_Type_Channel");
    }
}

public sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> builder)
    {
        builder.ToEntityTable("SystemSettings");

        builder.Property(setting => setting.Key).RequiredText(128);
        // Setting values are loosely typed text (numbers, flags, comma lists or serialized JSON).
        builder.Property(setting => setting.Value).IsRequired().HasColumnType("text");
        builder.Property(setting => setting.ValueType).EnumAsString();
        builder.Property(setting => setting.Description).OptionalText(500);
        builder.Property(setting => setting.UpdatedAt).IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(setting => setting.UpdatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(setting => setting.Key).IsUnique().HasDatabaseName("UX_SystemSettings_Key");
        builder.HasIndex(setting => setting.UpdatedByUserId).HasDatabaseName("IX_SystemSettings_UpdatedByUserId");
    }
}

public sealed class PushDeviceConfiguration : IEntityTypeConfiguration<PushDevice>
{
    public void Configure(EntityTypeBuilder<PushDevice> builder)
    {
        builder.ToEntityTable("PushDevices");

        builder.Property(device => device.ExpoPushToken).RequiredText(512);
        builder.Property(device => device.Platform).OptionalText(32);
        builder.Property(device => device.RegisteredAt).IsRequired();

        builder.HasOne(device => device.User)
            .WithMany()
            .HasForeignKey(device => device.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // An Expo push token identifies one device: registration is an upsert, never a duplicate row.
        builder.HasIndex(device => device.ExpoPushToken)
            .IsUnique()
            .HasDatabaseName("UX_PushDevices_ExpoPushToken");
        builder.HasIndex(device => new { device.UserId, device.IsActive })
            .HasDatabaseName("IX_PushDevices_UserId_IsActive");
    }
}
