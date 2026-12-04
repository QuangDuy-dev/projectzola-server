using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySocialApp.Application.DTOs.Common;
using MySocialApp.Application.DTOs.Friends;
using MySocialApp.Application.Interfaces;

namespace MySocialApp.Api.Controllers;

[ApiController]
[Route("api/friends")]
[Authorize]
public class FriendsController : ControllerBase
{
    private readonly IFriendService _friendService;

    public FriendsController(IFriendService friendService)
    {
        _friendService = friendService;
    }

    private Guid GetCurrentUserId()
    {
        return Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }

    [HttpPost("request/{targetUserId:guid}")]
    public async Task<ActionResult<ApiResponse<FriendRequestDto>>> SendRequest(Guid targetUserId)
    {
        var userId = GetCurrentUserId();
        var result = await _friendService.SendRequestAsync(userId, targetUserId, HttpContext.RequestAborted);
        var message = result.Status == "Accepted" ? "Friend request accepted." : "Friend request sent.";
        return Ok(ApiResponse<FriendRequestDto>.SuccessResponse(result, message));
    }

    [HttpPost("requests/{friendshipId:guid}/accept")]
    public async Task<ActionResult<ApiResponse<FriendRequestDto>>> AcceptRequest(Guid friendshipId)
    {
        var userId = GetCurrentUserId();
        var result = await _friendService.AcceptRequestAsync(userId, friendshipId, HttpContext.RequestAborted);
        return Ok(ApiResponse<FriendRequestDto>.SuccessResponse(result, "Friend request accepted."));
    }

    [HttpPost("requests/{friendshipId:guid}/reject")]
    public async Task<ActionResult<ApiResponse>> RejectRequest(Guid friendshipId)
    {
        var userId = GetCurrentUserId();
        await _friendService.RejectRequestAsync(userId, friendshipId, HttpContext.RequestAborted);
        return Ok(ApiResponse.SuccessResponse("Friend request rejected."));
    }

    [HttpDelete("request/{targetUserId:guid}")]
    public async Task<ActionResult<ApiResponse>> CancelRequest(Guid targetUserId)
    {
        var userId = GetCurrentUserId();
        await _friendService.CancelRequestAsync(userId, targetUserId, HttpContext.RequestAborted);
        return Ok(ApiResponse.SuccessResponse("Friend request cancelled."));
    }

    [HttpDelete("{friendUserId:guid}")]
    public async Task<ActionResult<ApiResponse>> Unfriend(Guid friendUserId)
    {
        var userId = GetCurrentUserId();
        await _friendService.UnfriendAsync(userId, friendUserId, HttpContext.RequestAborted);
        return Ok(ApiResponse.SuccessResponse("Unfriended successfully."));
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<PagedResult<FriendDto>>>> GetFriends(
        [FromQuery] Guid? userId,
        [FromQuery] PaginationParams pagination)
    {
        var currentUserId = GetCurrentUserId();
        var result = await _friendService.GetFriendsAsync(currentUserId, userId, pagination, HttpContext.RequestAborted);
        return Ok(ApiResponse<PagedResult<FriendDto>>.SuccessResponse(result));
    }

    [HttpGet("requests/incoming")]
    public async Task<ActionResult<ApiResponse<PagedResult<FriendRequestDto>>>> GetIncomingRequests([FromQuery] PaginationParams pagination)
    {
        var currentUserId = GetCurrentUserId();
        var result = await _friendService.GetIncomingRequestsAsync(currentUserId, pagination, HttpContext.RequestAborted);
        return Ok(ApiResponse<PagedResult<FriendRequestDto>>.SuccessResponse(result));
    }

    [HttpGet("requests/outgoing")]
    public async Task<ActionResult<ApiResponse<PagedResult<FriendRequestDto>>>> GetOutgoingRequests([FromQuery] PaginationParams pagination)
    {
        var currentUserId = GetCurrentUserId();
        var result = await _friendService.GetOutgoingRequestsAsync(currentUserId, pagination, HttpContext.RequestAborted);
        return Ok(ApiResponse<PagedResult<FriendRequestDto>>.SuccessResponse(result));
    }
}
