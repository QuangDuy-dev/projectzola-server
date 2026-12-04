namespace MySocialApp.Application.DTOs.Search;

public class UserSearchDto
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public string? Bio { get; set; }
    public string Role { get; set; } = string.Empty;
    public int FollowersCount { get; set; }
    public int FriendCount { get; set; }
    public string FriendshipStatus { get; set; } = "None";
    public Guid? FriendRequestId { get; set; }
}
