using Microsoft.EntityFrameworkCore;
using MySocialApp.Application.Common;
using MySocialApp.Application.DTOs.Presence;
using MySocialApp.Application.Interfaces;

namespace MySocialApp.Application.Services;

public class PresenceQueryService : IPresenceQueryService
{
    private readonly IApplicationDbContext _context;
    private readonly IUserPresenceService _presenceService;

    public PresenceQueryService(
        IApplicationDbContext context,
        IUserPresenceService presenceService)
    {
        _context = context;
        _presenceService = presenceService;
    }

    public async Task<IReadOnlyList<Guid>> GetAcceptedFriendIdsAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        return await FriendshipLookupHelper.GetAcceptedFriendIdsAsync(_context, userId, ct);
    }

    public async Task<IReadOnlyList<OnlineFriendDto>> GetOnlineFriendsAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        var friendIds = await FriendshipLookupHelper.GetAcceptedFriendIdsAsync(_context, userId, ct);
        if (friendIds.Count == 0)
            return Array.Empty<OnlineFriendDto>();

        var users = await _context.Users
            .AsNoTracking()
            .Where(u => friendIds.Contains(u.Id) && u.IsActive)
            .Select(u => new
            {
                u.Id,
                u.Username,
                u.DisplayName,
                u.AvatarUrl,
                u.LastSeenAt
            })
            .ToListAsync(ct);

        if (users.Count == 0)
            return Array.Empty<OnlineFriendDto>();

        var onlineSet = (await _presenceService.GetOnlineUsersAsync(users.Select(u => u.Id))).ToHashSet();

        return users
            .Select(u => new OnlineFriendDto
            {
                UserId = u.Id,
                Username = u.Username,
                DisplayName = u.DisplayName,
                AvatarUrl = u.AvatarUrl,
                IsOnline = onlineSet.Contains(u.Id),
                LastSeenAt = u.LastSeenAt,
                Relationship = "Friend"
            })
            .OrderByDescending(x => x.IsOnline)
            .ThenByDescending(x => x.LastSeenAt)
            .ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<UserPresenceStatusDto>> GetBatchPresenceAsync(
        Guid requesterUserId,
        IEnumerable<Guid> userIds,
        CancellationToken ct = default)
    {
        if (userIds == null)
            return Array.Empty<UserPresenceStatusDto>();

        var distinctIds = userIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Take(200)
            .ToList();

        if (distinctIds.Count == 0)
            return Array.Empty<UserPresenceStatusDto>();

        var users = await _context.Users
            .AsNoTracking()
            .Where(u => distinctIds.Contains(u.Id) && u.IsActive)
            .Select(u => new { u.Id, u.LastSeenAt })
            .ToListAsync(ct);

        if (users.Count == 0)
            return Array.Empty<UserPresenceStatusDto>();

        var acceptedFriendIds = (await FriendshipLookupHelper.GetAcceptedFriendIdsAsync(_context, requesterUserId, ct))
            .ToHashSet();

        var allowedIds = users
            .Where(u => u.Id == requesterUserId || acceptedFriendIds.Contains(u.Id))
            .Select(u => u.Id)
            .ToList();

        var onlineSet = allowedIds.Count > 0
            ? (await _presenceService.GetOnlineUsersAsync(allowedIds)).ToHashSet()
            : new HashSet<Guid>();

        return users
            .Select(u =>
            {
                var canSeePresence = u.Id == requesterUserId || acceptedFriendIds.Contains(u.Id);
                return new UserPresenceStatusDto
                {
                    UserId = u.Id,
                    IsOnline = canSeePresence && onlineSet.Contains(u.Id),
                    LastSeenAt = canSeePresence ? u.LastSeenAt : null
                };
            })
            .ToList();
    }

    public async Task UpdateLastSeenAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null)
            return;

        user.LastSeenAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);
    }
}
