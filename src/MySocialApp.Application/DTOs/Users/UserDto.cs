namespace MySocialApp.Application.DTOs.Users;

public class UserDto
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public string? Bio { get; set; }
    public string Role { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public int FollowerCount { get; set; }
    public int FollowingCount { get; set; }
    public int FriendCount { get; set; }
    public int PostCount { get; set; }
    public string FriendshipStatus { get; set; } = "None";
    public Guid? FriendRequestId { get; set; }
    public DateTime CreatedAt { get; set; }
}
