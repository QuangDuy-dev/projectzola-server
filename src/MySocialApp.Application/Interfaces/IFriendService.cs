using MySocialApp.Application.DTOs.Common;
using MySocialApp.Application.DTOs.Friends;

namespace MySocialApp.Application.Interfaces;

public interface IFriendService
{
    Task<FriendRequestDto> SendRequestAsync(Guid currentUserId, Guid targetUserId, CancellationToken ct = default);
    Task<FriendRequestDto> AcceptRequestAsync(Guid currentUserId, Guid friendshipId, CancellationToken ct = default);
    Task RejectRequestAsync(Guid currentUserId, Guid friendshipId, CancellationToken ct = default);
    Task CancelRequestAsync(Guid currentUserId, Guid targetUserId, CancellationToken ct = default);
    Task UnfriendAsync(Guid currentUserId, Guid friendUserId, CancellationToken ct = default);
    Task<PagedResult<FriendDto>> GetFriendsAsync(Guid currentUserId, Guid? userId, PaginationParams pagination, CancellationToken ct = default);
    Task<PagedResult<FriendRequestDto>> GetIncomingRequestsAsync(Guid currentUserId, PaginationParams pagination, CancellationToken ct = default);
    Task<PagedResult<FriendRequestDto>> GetOutgoingRequestsAsync(Guid currentUserId, PaginationParams pagination, CancellationToken ct = default);
}
