using MySocialApp.Application.DTOs.Chat;
using MySocialApp.Application.DTOs.Users;

namespace MySocialApp.Application.Interfaces;

public interface IAutoReplyService
{
    Task<AutoReplySettingsDto> GetSettingsAsync(Guid userId, CancellationToken ct = default);
    Task<AutoReplySettingsDto> UpdateSettingsAsync(Guid userId, UpdateAutoReplySettingsRequest request, CancellationToken ct = default);
    Task<MessageDto?> TryGenerateAutoReplyAsync(Guid conversationId, Guid triggeringMessageId, CancellationToken ct = default);
}
