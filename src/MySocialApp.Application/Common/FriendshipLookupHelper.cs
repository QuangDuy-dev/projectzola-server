using Microsoft.EntityFrameworkCore;
using MySocialApp.Application.Interfaces;
using MySocialApp.Domain.Entities;
using MySocialApp.Domain.Enums;

namespace MySocialApp.Application.Common;

internal static class FriendshipLookupHelper
{
    public static (string Status, Guid? RequestId) ResolveRelationship(Guid currentUserId, Friendship? friendship)
    {
        if (friendship == null)
            return ("None", null);

        if (friendship.Status == FriendshipStatus.Accepted)
            return ("Accepted", friendship.Id);

        return friendship.RequesterId == currentUserId
            ? ("PendingSent", friendship.Id)
            : ("PendingReceived", friendship.Id);
    }

    public static async Task<List<Guid>> GetAcceptedFriendIdsAsync(
        IApplicationDbContext context,
        Guid userId,
        CancellationToken ct = default)
    {
        var friendships = await context.Friendships
            .AsNoTracking()
            .Where(f => f.Status == FriendshipStatus.Accepted
                        && (f.RequesterId == userId || f.AddresseeId == userId))
            .Select(f => new { f.RequesterId, f.AddresseeId })
            .ToListAsync(ct);

        return friendships
            .Select(f => f.RequesterId == userId ? f.AddresseeId : f.RequesterId)
            .Where(id => id != userId)
            .Distinct()
            .ToList();
    }

    public static async Task<int> GetFriendCountAsync(
        IApplicationDbContext context,
        Guid userId,
        CancellationToken ct = default)
    {
        return await context.Friendships
            .AsNoTracking()
            .CountAsync(f => f.Status == FriendshipStatus.Accepted
                             && (f.RequesterId == userId || f.AddresseeId == userId), ct);
    }

    public static async Task<(string Status, Guid? RequestId)> GetRelationshipAsync(
        IApplicationDbContext context,
        Guid? currentUserId,
        Guid targetUserId,
        CancellationToken ct = default)
    {
        if (!currentUserId.HasValue || currentUserId.Value == Guid.Empty || currentUserId.Value == targetUserId)
            return ("None", null);

        var viewerId = currentUserId.Value;
        var friendship = await context.Friendships
            .AsNoTracking()
            .FirstOrDefaultAsync(f =>
                (f.RequesterId == viewerId && f.AddresseeId == targetUserId) ||
                (f.RequesterId == targetUserId && f.AddresseeId == viewerId), ct);

        return ResolveRelationship(viewerId, friendship);
    }

    public static async Task<Dictionary<Guid, (string Status, Guid? RequestId)>> GetBatchRelationshipsAsync(
        IApplicationDbContext context,
        Guid? currentUserId,
        IReadOnlyCollection<Guid> targetUserIds,
        CancellationToken ct = default)
    {
        var result = new Dictionary<Guid, (string Status, Guid? RequestId)>();
        if (!currentUserId.HasValue || currentUserId.Value == Guid.Empty || targetUserIds.Count == 0)
            return result;

        var viewerId = currentUserId.Value;
        var ids = targetUserIds.Where(id => id != Guid.Empty && id != viewerId).Distinct().ToList();
        if (ids.Count == 0)
            return result;

        var friendships = await context.Friendships
            .AsNoTracking()
            .Where(f => (f.RequesterId == viewerId && ids.Contains(f.AddresseeId)) ||
                        (f.AddresseeId == viewerId && ids.Contains(f.RequesterId)))
            .ToListAsync(ct);

        foreach (var f in friendships)
        {
            var otherId = f.RequesterId == viewerId ? f.AddresseeId : f.RequesterId;
            result[otherId] = ResolveRelationship(viewerId, f);
        }

        return result;
    }

    public static async Task<Dictionary<Guid, int>> GetBatchFriendCountsAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default)
    {
        var ids = userIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var counts = ids.ToDictionary(id => id, _ => 0);
        if (ids.Count == 0)
            return counts;

        var friendships = await context.Friendships
            .AsNoTracking()
            .Where(f => f.Status == FriendshipStatus.Accepted
                        && (ids.Contains(f.RequesterId) || ids.Contains(f.AddresseeId)))
            .Select(f => new { f.RequesterId, f.AddresseeId })
            .ToListAsync(ct);

        foreach (var f in friendships)
        {
            if (counts.ContainsKey(f.RequesterId)) counts[f.RequesterId]++;
            if (counts.ContainsKey(f.AddresseeId)) counts[f.AddresseeId]++;
        }

        return counts;
    }
}
