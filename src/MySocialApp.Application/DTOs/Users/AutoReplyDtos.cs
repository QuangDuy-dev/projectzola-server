namespace MySocialApp.Application.DTOs.Users;

public class AutoReplySettingsDto
{
    public bool EnableFirstMessageReply { get; set; }
    public string? FirstMessageContent { get; set; }
    public bool EnableOfflineReply { get; set; }
    public string? OfflineMessageContent { get; set; }
    public int OfflineCooldownMinutes { get; set; } = 30;
    public string Audience { get; set; } = "All";
}

public class UpdateAutoReplySettingsRequest
{
    public bool EnableFirstMessageReply { get; set; }
    public string? FirstMessageContent { get; set; }
    public bool EnableOfflineReply { get; set; }
    public string? OfflineMessageContent { get; set; }
    public int OfflineCooldownMinutes { get; set; } = 30;
    public string Audience { get; set; } = "All";
}
