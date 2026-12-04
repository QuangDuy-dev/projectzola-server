using MySocialApp.Domain.Common;

namespace MySocialApp.Domain.Entities;

public class AutoReplyLog : BaseEntity
{
    public Guid ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;
    public Guid ReceiverUserId { get; set; }
    public User ReceiverUser { get; set; } = null!;
    public Guid TriggerSenderUserId { get; set; }
    public User TriggerSenderUser { get; set; } = null!;
    public string TriggerType { get; set; } = string.Empty;
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}
