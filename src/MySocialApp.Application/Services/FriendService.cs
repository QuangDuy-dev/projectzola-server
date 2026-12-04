using Microsoft.EntityFrameworkCore;
using MySocialApp.Application.Common;
using MySocialApp.Application.DTOs.Common;
using MySocialApp.Application.DTOs.Friends;
using MySocialApp.Application.Interfaces;
using MySocialApp.Domain.Entities;
using MySocialApp.Domain.Enums;

namespace MySocialApp.Application.Services;

public class FriendService : IFriendService
{
    private readonly IApplicationDbContext _context;
    private readonly INotificationService? _notificationService;

    public FriendService(
        IApplicationDbContext context,
        INotificationService? notificationService = null)
    {
        _context = context;
        _notificationService = notificationService;
    }

    public async Task<FriendRequestDto> SendRequestAsync(Guid currentUserId, Guid targetUserId, CancellationToken ct = default)
    {
        if (currentUserId == targetUserId)
            throw new InvalidOperationException("Cannot send a friend request to yourself.");

        var requester = await _context.Users.FindAsync(new object[] { currentUserId }, ct)
            ?? throw new KeyNotFoundException("User not found.");
        var target = await _context.Users.FindAsync(new object[] { targetUserId }, ct)
            ?? throw new KeyNotFoundException("Target user not found.");

        if (!target.IsActive)
            throw new InvalidOperationException("Target user account is inactive.");

        var existing = await _context.Friendships
            .FirstOrDefaultAsync(f =>
                (f.RequesterId == currentUserId && f.AddresseeId == targetUserId) ||
                (f.RequesterId == targetUserId && f.AddresseeId == currentUserId), ct);

        if (existing != null)
        {
            if (existing.Status == FriendshipStatus.Accepted)
                throw new InvalidOperationException("You are already friends with this user.");

            if (existing.RequesterId == currentUserId)
                throw new InvalidOperationException("Friend request already sent.");

            // Reverse pending request exists from target -> currentUser: accept it cleanly
            return await AcceptExistingRequestAsync(existing, currentUserId, target, requester, ct);
        }

        var friendship = new Friendship
        {
            RequesterId = currentUserId,
            AddresseeId = targetUserId,
            Status = FriendshipStatus.Pending
        };

        _context.Friendships.Add(friendship);
        await _context.SaveChangesAsync(ct);

        if (_notificationService != null)
        {
            var requesterName = GetDisplayName(requester);
            await _notificationService.CreateAsync(
                targetUserId,
                NotificationType.FriendRequestReceived,
                "Lời mời kết bạn",
                $"{requesterName} đã gửi cho bạn lời mời kết bạn.",
                friendship.Id);
        }

        return MapRequestToDto(friendship, target, currentUserId);
    }

    public async Task<FriendRequestDto> AcceptRequestAsync(Guid currentUserId, Guid friendshipId, CancellationToken ct = default)
    {
        var friendship = await _context.Friendships
            .Include(f => f.Requester)
            .Include(f => f.Addressee)
            .FirstOrDefaultAsync(f => f.Id == friendshipId, ct)
            ?? throw new KeyNotFoundException("Friend request not found.");

        if (friendship.AddresseeId != currentUserId)
            throw new UnauthorizedAccessException("Only the recipient can accept this friend request.");

        if (friendship.Status == FriendshipStatus.Accepted)
            throw new InvalidOperationException("Friend request has already been accepted.");

        return await AcceptExistingRequestAsync(friendship, currentUserId, friendship.Requester, friendship.Addressee, ct);
    }

    public async Task RejectRequestAsync(Guid currentUserId, Guid friendshipId, CancellationToken ct = default)
    {
        var friendship = await _context.Friendships
            .FirstOrDefaultAsync(f => f.Id == friendshipId, ct)
            ?? throw new KeyNotFoundException("Friend request not found.");

        if (friendship.AddresseeId != currentUserId)
            throw new UnauthorizedAccessException("Only the recipient can reject this friend request.");

        if (friendship.Status != FriendshipStatus.Pending)
            throw new InvalidOperationException("Cannot reject an already accepted friendship.");

        _context.Friendships.Remove(friendship);
        await _context.SaveChangesAsync(ct);

        await MarkFriendRequestNotificationsReadAsync(currentUserId, friendship.Id, ct);
    }

    public async Task CancelRequestAsync(Guid currentUserId, Guid targetUserId, CancellationToken ct = default)
    {
        var friendship = await _context.Friendships
            .FirstOrDefaultAsync(f =>
                f.RequesterId == currentUserId &&
                f.AddresseeId == targetUserId &&
                f.Status == FriendshipStatus.Pending, ct)
            ?? throw new KeyNotFoundException("Outgoing friend request not found.");

        _context.Friendships.Remove(friendship);
        await _context.SaveChangesAsync(ct);
    }

    public async Task UnfriendAsync(Guid currentUserId, Guid friendUserId, CancellationToken ct = default)
    {
        var friendship = await _context.Friendships
            .FirstOrDefaultAsync(f =>
                f.Status == FriendshipStatus.Accepted &&
                ((f.RequesterId == currentUserId && f.AddresseeId == friendUserId) ||
                 (f.RequesterId == friendUserId && f.AddresseeId == currentUserId)), ct)
            ?? throw new KeyNotFoundException("Friendship not found.");

        _context.Friendships.Remove(friendship);
        await _context.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<FriendDto>> GetFriendsAsync(
        Guid currentUserId,
        Guid? userId,
        PaginationParams pagination,
        CancellationToken ct = default)
    {
        var targetUserId = userId.HasValue && userId.Value != Guid.Empty ? userId.Value : currentUserId;

        var query = _context.Friendships
            .AsNoTracking()
            .Include(f => f.Requester)
            .Include(f => f.Addressee)
            .Where(f => f.Status == FriendshipStatus.Accepted &&
                        (f.RequesterId == targetUserId || f.AddresseeId == targetUserId) &&
                        (f.RequesterId == targetUserId ? f.Addressee.IsActive : f.Requester.IsActive));

        var totalItems = await query.CountAsync(ct);
        var friendships = await query
            .OrderByDescending(f => f.AcceptedAt ?? f.CreatedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        var friendUsers = friendships
            .Select(f => new
            {
                Friendship = f,
                FriendUser = f.RequesterId == targetUserId ? f.Addressee : f.Requester
            })
            .ToList();

        var friendUserIds = friendUsers.Select(x => x.FriendUser.Id).Distinct().ToList();
        var friendCounts = await FriendshipLookupHelper.GetBatchFriendCountsAsync(_context, friendUserIds, ct);
        var viewerRelationships = await FriendshipLookupHelper.GetBatchRelationshipsAsync(_context, currentUserId, friendUserIds, ct);

        var followingIds = friendUserIds.Count > 0
            ? (await _context.Follows
                .AsNoTracking()
                .Where(f => f.FollowerId == currentUserId && friendUserIds.Contains(f.FollowingId))
                .Select(f => f.FollowingId)
                .ToListAsync(ct)).ToHashSet()
            : new HashSet<Guid>();

        var followerCounts = friendUserIds.Count > 0
            ? await _context.Follows
                .AsNoTracking()
                .Where(f => friendUserIds.Contains(f.FollowingId))
                .GroupBy(f => f.FollowingId)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UserId, x => x.Count, ct)
            : new Dictionary<Guid, int>();

        var followingCounts = friendUserIds.Count > 0
            ? await _context.Follows
                .AsNoTracking()
                .Where(f => friendUserIds.Contains(f.FollowerId))
                .GroupBy(f => f.FollowerId)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UserId, x => x.Count, ct)
            : new Dictionary<Guid, int>();

        var items = friendUsers.Select(x =>
        {
            var u = x.FriendUser;
            var (relStatus, relRequestId) = targetUserId == currentUserId
                ? ("Accepted", (Guid?)x.Friendship.Id)
                : viewerRelationships.GetValueOrDefault(u.Id, ("None", null));

            return new FriendDto
            {
                Id = u.Id,
                Username = u.Username,
                DisplayName = u.DisplayName,
                AvatarUrl = u.AvatarUrl,
                Bio = u.Bio,
                FriendCount = friendCounts.GetValueOrDefault(u.Id, 0),
                FollowerCount = followerCounts.GetValueOrDefault(u.Id, 0),
                FollowingCount = followingCounts.GetValueOrDefault(u.Id, 0),
                IsFollowing = followingIds.Contains(u.Id),
                FriendshipStatus = relStatus,
                FriendRequestId = relRequestId,
                AcceptedAt = x.Friendship.AcceptedAt,
                CreatedAt = u.CreatedAt
            };
        }).ToList();

        return new PagedResult<FriendDto>
        {
            Items = items,
            Page = pagination.Page,
            PageSize = pagination.PageSize,
            TotalItems = totalItems
        };
    }

    public async Task<PagedResult<FriendRequestDto>> GetIncomingRequestsAsync(
        Guid currentUserId,
        PaginationParams pagination,
        CancellationToken ct = default)
    {
        var query = _context.Friendships
            .AsNoTracking()
            .Include(f => f.Requester)
            .Where(f => f.AddresseeId == currentUserId &&
                        f.Status == FriendshipStatus.Pending &&
                        f.Requester.IsActive);

        var totalItems = await query.CountAsync(ct);
        var requests = await query
            .OrderByDescending(f => f.CreatedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        return new PagedResult<FriendRequestDto>
        {
            Items = requests.Select(f => MapRequestToDto(f, f.Requester, currentUserId)).ToList(),
            Page = pagination.Page,
            PageSize = pagination.PageSize,
            TotalItems = totalItems
        };
    }

    public async Task<PagedResult<FriendRequestDto>> GetOutgoingRequestsAsync(
        Guid currentUserId,
        PaginationParams pagination,
        CancellationToken ct = default)
    {
        var query = _context.Friendships
            .AsNoTracking()
            .Include(f => f.Addressee)
            .Where(f => f.RequesterId == currentUserId &&
                        f.Status == FriendshipStatus.Pending &&
                        f.Addressee.IsActive);

        var totalItems = await query.CountAsync(ct);
        var requests = await query
            .OrderByDescending(f => f.CreatedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        return new PagedResult<FriendRequestDto>
        {
            Items = requests.Select(f => MapRequestToDto(f, f.Addressee, currentUserId)).ToList(),
            Page = pagination.Page,
            PageSize = pagination.PageSize,
            TotalItems = totalItems
        };
    }

    private async Task<FriendRequestDto> AcceptExistingRequestAsync(
        Friendship friendship,
        Guid addresseeUserId,
        User requester,
        User addressee,
        CancellationToken ct)
    {
        friendship.Status = FriendshipStatus.Accepted;
        friendship.AcceptedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);

        await MarkFriendRequestNotificationsReadAsync(addresseeUserId, friendship.Id, ct);

        if (_notificationService != null)
        {
            var addresseeName = GetDisplayName(addressee);
            await _notificationService.CreateAsync(
                friendship.RequesterId,
                NotificationType.FriendRequestAccepted,
                "Đã chấp nhận kết bạn",
                $"{addresseeName} đã chấp nhận lời mời kết bạn của bạn.",
                friendship.AddresseeId);
        }

        return MapRequestToDto(friendship, requester, addresseeUserId);
    }

    private async Task MarkFriendRequestNotificationsReadAsync(Guid userId, Guid friendshipId, CancellationToken ct)
    {
        var unreadIds = await _context.Notifications
            .Where(n => n.UserId == userId
                        && n.Type == NotificationType.FriendRequestReceived
                        && n.RelatedEntityId == friendshipId
                        && !n.IsRead)
            .Select(n => n.Id)
            .ToListAsync(ct);

        if (unreadIds.Count == 0)
            return;

        if (_notificationService != null)
        {
            foreach (var notifId in unreadIds)
            {
                await _notificationService.MarkAsReadAsync(notifId, userId);
            }
        }
        else
        {
            var notifs = await _context.Notifications
                .Where(n => unreadIds.Contains(n.Id))
                .ToListAsync(ct);
            var now = DateTime.UtcNow;
            foreach (var n in notifs)
            {
                n.IsRead = true;
                n.ReadAt = now;
            }
            await _context.SaveChangesAsync(ct);
        }
    }

    private static string GetDisplayName(User user)
    {
        return !string.IsNullOrWhiteSpace(user.DisplayName) ? user.DisplayName : user.Username;
    }

    private static FriendRequestDto MapRequestToDto(Friendship friendship, User otherUser, Guid currentUserId)
    {
        var (relStatus, _) = FriendshipLookupHelper.ResolveRelationship(currentUserId, friendship);
        return new FriendRequestDto
        {
            Id = friendship.Id,
            RequesterId = friendship.RequesterId,
            AddresseeId = friendship.AddresseeId,
            Status = friendship.Status.ToString(),
            FriendshipStatus = relStatus,
            CreatedAt = friendship.CreatedAt,
            AcceptedAt = friendship.AcceptedAt,
            User = new FriendRequestUserDto
            {
                Id = otherUser.Id,
                Username = otherUser.Username,
                DisplayName = otherUser.DisplayName,
                AvatarUrl = otherUser.AvatarUrl,
                Bio = otherUser.Bio
            }
        };
    }
}
