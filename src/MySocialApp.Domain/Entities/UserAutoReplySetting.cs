using MySocialApp.Domain.Common;
using MySocialApp.Domain.Enums;

namespace MySocialApp.Domain.Entities;

public class UserAutoReplySetting : BaseEntity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public bool EnableFirstMessageReply { get; set; } = false;
    public string? FirstMessageContent { get; set; }
    public bool EnableOfflineReply { get; set; } = false;
    public string? OfflineMessageContent { get; set; }
    public int OfflineCooldownMinutes { get; set; } = 30;
    public AutoReplyAudience Audience { get; set; } = AutoReplyAudience.All;
}
