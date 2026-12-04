using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MySocialApp.Domain.Entities;

namespace MySocialApp.Infrastructure.Data.Configurations;

public class AutoReplyLogConfiguration : IEntityTypeConfiguration<AutoReplyLog>
{
    public void Configure(EntityTypeBuilder<AutoReplyLog> builder)
    {
        builder.HasKey(l => l.Id);

        builder.Property(l => l.TriggerType).HasMaxLength(32).IsRequired();

        builder.HasOne(l => l.Conversation)
            .WithMany()
            .HasForeignKey(l => l.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(l => l.ReceiverUser)
            .WithMany()
            .HasForeignKey(l => l.ReceiverUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.TriggerSenderUser)
            .WithMany()
            .HasForeignKey(l => l.TriggerSenderUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.ConversationId, l.ReceiverUserId, l.TriggerSenderUserId, l.TriggerType, l.SentAt });
    }
}
