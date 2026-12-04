namespace MySocialApp.Application.DTOs.Friends;

public class FriendDto
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public string? Bio { get; set; }
    public int FriendCount { get; set; }
    public int FollowerCount { get; set; }
    public int FollowingCount { get; set; }
    public bool IsFollowing { get; set; }
    public string FriendshipStatus { get; set; } = "Accepted";
    public Guid? FriendRequestId { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class FriendRequestDto
{
    public Guid Id { get; set; }
    public Guid RequesterId { get; set; }
    public Guid AddresseeId { get; set; }
    public string Status { get; set; } = "Pending";
    public string FriendshipStatus { get; set; } = "PendingReceived";
    public DateTime CreatedAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public FriendRequestUserDto User { get; set; } = null!;
}

public class FriendRequestUserDto
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public string? Bio { get; set; }
}
