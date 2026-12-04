using Microsoft.EntityFrameworkCore;
using MySocialApp.Application.DTOs.Chat;
using MySocialApp.Application.DTOs.Users;
using MySocialApp.Application.Interfaces;
using MySocialApp.Domain.Entities;
using MySocialApp.Domain.Enums;

namespace MySocialApp.Application.Services;

public class AutoReplyService : IAutoReplyService
{
    private const string FirstMessageTriggerType = "FirstMessage";
    private const string OfflineTriggerType = "Offline";
    private const int MaxContentLength = 1000;
    private const int MaxCooldownMinutes = 10080;

    private readonly IApplicationDbContext _context;
    private readonly IUserPresenceService? _presenceService;

    public AutoReplyService(
        IApplicationDbContext context,
        IUserPresenceService? presenceService = null)
    {
        _context = context;
        _presenceService = presenceService;
    }

    public async Task<AutoReplySettingsDto> GetSettingsAsync(Guid userId, CancellationToken ct = default)
    {
        var setting = await _context.UserAutoReplySettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId, ct);

        if (setting == null)
        {
            return new AutoReplySettingsDto
            {
                EnableFirstMessageReply = false,
                FirstMessageContent = null,
                EnableOfflineReply = false,
                OfflineMessageContent = null,
                OfflineCooldownMinutes = 30,
                Audience = AutoReplyAudience.All.ToString()
            };
        }

        return MapSettingToDto(setting);
    }

    public async Task<AutoReplySettingsDto> UpdateSettingsAsync(
        Guid userId,
        UpdateAutoReplySettingsRequest request,
        CancellationToken ct = default)
    {
        if (request == null)
            throw new ArgumentException("Invalid auto-reply settings.");

        if (!Enum.TryParse<AutoReplyAudience>(request.Audience?.Trim(), ignoreCase: true, out var audience))
            throw new ArgumentException("Audience must be All, FriendsOnly, or StrangersOnly.");

        if (request.OfflineCooldownMinutes < 1 || request.OfflineCooldownMinutes > MaxCooldownMinutes)
            throw new ArgumentException($"Offline cooldown minutes must be between 1 and {MaxCooldownMinutes}.");

        var firstContent = string.IsNullOrWhiteSpace(request.FirstMessageContent)
            ? null
            : request.FirstMessageContent.Trim();
        var offlineContent = string.IsNullOrWhiteSpace(request.OfflineMessageContent)
            ? null
            : request.OfflineMessageContent.Trim();

        if (firstContent != null && firstContent.Length > MaxContentLength)
            throw new ArgumentException($"First message auto-reply content cannot exceed {MaxContentLength} characters.");

        if (offlineContent != null && offlineContent.Length > MaxContentLength)
            throw new ArgumentException($"Offline auto-reply content cannot exceed {MaxContentLength} characters.");

        if (request.EnableFirstMessageReply && string.IsNullOrWhiteSpace(firstContent))
            throw new ArgumentException("First message auto-reply content is required when enabled.");

        if (request.EnableOfflineReply && string.IsNullOrWhiteSpace(offlineContent))
            throw new ArgumentException("Offline auto-reply content is required when enabled.");

        var setting = await _context.UserAutoReplySettings
            .FirstOrDefaultAsync(s => s.UserId == userId, ct);

        if (setting == null)
        {
            setting = new UserAutoReplySetting { UserId = userId };
            _context.UserAutoReplySettings.Add(setting);
        }

        setting.EnableFirstMessageReply = request.EnableFirstMessageReply;
        setting.FirstMessageContent = firstContent;
        setting.EnableOfflineReply = request.EnableOfflineReply;
        setting.OfflineMessageContent = offlineContent;
        setting.OfflineCooldownMinutes = request.OfflineCooldownMinutes;
        setting.Audience = audience;

        await _context.SaveChangesAsync(ct);

        return MapSettingToDto(setting);
    }

    public async Task<MessageDto?> TryGenerateAutoReplyAsync(
        Guid conversationId,
        Guid triggeringMessageId,
        CancellationToken ct = default)
    {
        var triggeringMessage = await _context.Messages
            .AsNoTracking()
            .Include(m => m.Conversation)
                .ThenInclude(c => c.Members)
            .FirstOrDefaultAsync(m => m.Id == triggeringMessageId && m.ConversationId == conversationId, ct);

        if (triggeringMessage == null ||
            triggeringMessage.IsDeleted ||
            triggeringMessage.IsAutoReply ||
            triggeringMessage.Type == MessageType.System)
        {
            return null;
        }

        var conversation = triggeringMessage.Conversation;
        if (conversation == null || conversation.Type != ConversationType.Direct || conversation.IsDisbanded)
            return null;

        var senderId = triggeringMessage.SenderId;
        var recipientMember = conversation.Members.FirstOrDefault(m => m.UserId != senderId);
        if (recipientMember == null)
            return null;

        var recipientId = recipientMember.UserId;
        var recipientIsActive = await _context.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == recipientId && u.IsActive, ct);

        if (!recipientIsActive)
            return null;

        var setting = await _context.UserAutoReplySettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == recipientId, ct);

        if (setting == null)
            return null;

        if (!await MatchesAudienceAsync(recipientId, senderId, setting.Audience, ct))
            return null;

        // Priority 1: FirstMessage auto-reply
        if (setting.EnableFirstMessageReply && !string.IsNullOrWhiteSpace(setting.FirstMessageContent))
        {
            var hasPriorSenderMessage = await _context.Messages
                .AsNoTracking()
                .AnyAsync(m => m.ConversationId == conversationId
                               && m.SenderId == senderId
                               && !m.IsDeleted
                               && m.Id != triggeringMessage.Id, ct);

            var hasFirstMessageLog = await _context.AutoReplyLogs
                .AsNoTracking()
                .AnyAsync(l => l.ConversationId == conversationId
                               && l.ReceiverUserId == recipientId
                               && l.TriggerSenderUserId == senderId
                               && l.TriggerType == FirstMessageTriggerType, ct);

            if (!hasPriorSenderMessage && !hasFirstMessageLog)
            {
                return await CreateAutoReplyMessageAsync(
                    conversationId,
                    recipientId,
                    senderId,
                    FirstMessageTriggerType,
                    setting.FirstMessageContent.Trim(),
                    ct);
            }
        }

        // Priority 2: Offline auto-reply (only if FirstMessage did not trigger)
        if (setting.EnableOfflineReply && !string.IsNullOrWhiteSpace(setting.OfflineMessageContent))
        {
            var isOnline = _presenceService != null && await _presenceService.IsUserOnlineAsync(recipientId);
            if (isOnline)
                return null;

            var lastOfflineLog = await _context.AutoReplyLogs
                .AsNoTracking()
                .Where(l => l.ConversationId == conversationId
                            && l.ReceiverUserId == recipientId
                            && l.TriggerSenderUserId == senderId
                            && l.TriggerType == OfflineTriggerType)
                .OrderByDescending(l => l.SentAt)
                .FirstOrDefaultAsync(ct);

            if (lastOfflineLog != null)
            {
                var recipientRepliedSinceLastOfflineLog = await _context.Messages
                    .AsNoTracking()
                    .AnyAsync(m => m.ConversationId == conversationId
                                   && m.SenderId == recipientId
                                   && !m.IsAutoReply
                                   && !m.IsDeleted
                                   && m.CreatedAt > lastOfflineLog.SentAt, ct);

                var cooldownMinutes = Math.Max(1, setting.OfflineCooldownMinutes);
                if (!recipientRepliedSinceLastOfflineLog &&
                    lastOfflineLog.SentAt.AddMinutes(cooldownMinutes) > DateTime.UtcNow)
                {
                    return null;
                }
            }

            return await CreateAutoReplyMessageAsync(
                conversationId,
                recipientId,
                senderId,
                OfflineTriggerType,
                setting.OfflineMessageContent.Trim(),
                ct);
        }

        return null;
    }

    private async Task<bool> MatchesAudienceAsync(
        Guid recipientId,
        Guid senderId,
        AutoReplyAudience audience,
        CancellationToken ct)
    {
        if (audience == AutoReplyAudience.All)
            return true;

        var isFriend = await _context.Friendships
            .AsNoTracking()
            .AnyAsync(f => f.Status == FriendshipStatus.Accepted &&
                           ((f.RequesterId == recipientId && f.AddresseeId == senderId) ||
                            (f.RequesterId == senderId && f.AddresseeId == recipientId)), ct);

        return audience switch
        {
            AutoReplyAudience.FriendsOnly => isFriend,
            AutoReplyAudience.StrangersOnly => !isFriend,
            _ => true
        };
    }

    private async Task<MessageDto> CreateAutoReplyMessageAsync(
        Guid conversationId,
        Guid recipientId,
        Guid triggerSenderId,
        string triggerType,
        string content,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        var message = new Message
        {
            ConversationId = conversationId,
            SenderId = recipientId,
            Type = MessageType.Text,
            Content = content,
            IsAutoReply = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        var log = new AutoReplyLog
        {
            ConversationId = conversationId,
            ReceiverUserId = recipientId,
            TriggerSenderUserId = triggerSenderId,
            TriggerType = triggerType,
            SentAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.Messages.Add(message);
        _context.AutoReplyLogs.Add(log);

        var conversation = await _context.Conversations.FirstOrDefaultAsync(c => c.Id == conversationId, ct);
        if (conversation != null)
        {
            conversation.UpdatedAt = now;
        }

        await _context.SaveChangesAsync(ct);

        var saved = await ChatService.IncludeFullMessageDetails(_context.Messages)
            .FirstAsync(m => m.Id == message.Id, ct);

        return ChatService.MapMessageToDto(saved, triggerSenderId);
    }

    private static AutoReplySettingsDto MapSettingToDto(UserAutoReplySetting setting)
    {
        return new AutoReplySettingsDto
        {
            EnableFirstMessageReply = setting.EnableFirstMessageReply,
            FirstMessageContent = setting.FirstMessageContent,
            EnableOfflineReply = setting.EnableOfflineReply,
            OfflineMessageContent = setting.OfflineMessageContent,
            OfflineCooldownMinutes = setting.OfflineCooldownMinutes,
            Audience = setting.Audience.ToString()
        };
    }
}
