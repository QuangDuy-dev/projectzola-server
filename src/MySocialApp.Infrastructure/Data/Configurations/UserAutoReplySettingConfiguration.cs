using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MySocialApp.Domain.Entities;
using MySocialApp.Domain.Enums;

namespace MySocialApp.Infrastructure.Data.Configurations;

public class UserAutoReplySettingConfiguration : IEntityTypeConfiguration<UserAutoReplySetting>
{
    public void Configure(EntityTypeBuilder<UserAutoReplySetting> builder)
    {
        builder.HasKey(s => s.Id);

        builder.Property(s => s.EnableFirstMessageReply).HasDefaultValue(false).ValueGeneratedNever();
        builder.Property(s => s.FirstMessageContent).HasMaxLength(1000);
        builder.Property(s => s.EnableOfflineReply).HasDefaultValue(false).ValueGeneratedNever();
        builder.Property(s => s.OfflineMessageContent).HasMaxLength(1000);
        builder.Property(s => s.OfflineCooldownMinutes).HasDefaultValue(30).ValueGeneratedNever();
        builder.Property(s => s.Audience)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(AutoReplyAudience.All)
            .ValueGeneratedNever();

        builder.HasOne(s => s.User)
            .WithOne(u => u.AutoReplySetting)
            .HasForeignKey<UserAutoReplySetting>(s => s.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(s => s.UserId).IsUnique();
    }
}
