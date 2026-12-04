using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MySocialApp.Api.Controllers;
using MySocialApp.Application.DTOs.Auth;
using MySocialApp.Application.DTOs.Chat;
using MySocialApp.Application.DTOs.Common;
using MySocialApp.Application.DTOs.Friends;
using MySocialApp.Application.DTOs.Notifications;
using MySocialApp.Application.DTOs.Presence;
using MySocialApp.Application.DTOs.Search;
using MySocialApp.Application.DTOs.Users;
using MySocialApp.Application.Services;
using MySocialApp.Domain.Entities;
using MySocialApp.Domain.Enums;
using MySocialApp.Infrastructure.Data;
using MySocialApp.Infrastructure.Services;

namespace MySocialApp.Tests;

public class FriendAndPrivacyTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public FriendAndPrivacyTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    private static User MakeUser(string name, bool isActive = true) => new()
    {
        Id = Guid.NewGuid(),
        Username = $"f_{name}_{Guid.NewGuid():N}"[..16],
        Email = $"{name}_{Guid.NewGuid():N}@friends.local",
        DisplayName = name,
        PasswordHash = "hash",
        IsActive = isActive
    };

    private async Task<(Guid UserId, string Token, HttpClient Client)> CreateApiUserAsync(string prefix, string displayName)
    {
        var username = $"{prefix}_{Guid.NewGuid():N}"[..16];
        const string password = "Password123!";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MySocialAppDbContext>();
            var hasher = new PasswordHasher<User>();
            var user = new User
            {
                Username = username,
                Email = $"{username}@friends.local",
                DisplayName = displayName,
                Role = UserRole.User,
                IsActive = true,
                TokenVersion = 1
            };
            user.PasswordHash = hasher.HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClient();
        var loginRes = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Identifier = username,
            Password = password
        });
        loginRes.EnsureSuccessStatusCode();
        var auth = (await loginRes.Content.ReadFromJsonAsync<ApiResponse<AuthResponse>>())!.Data!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (auth.User.Id, auth.AccessToken, client);
    }

    [Fact]
    public async Task FriendService_FullLifecycle_SendAcceptRejectCancelUnfriendAndNotifications()
    {
        using var context = TestDbContextFactory.Create(nameof(FriendService_FullLifecycle_SendAcceptRejectCancelUnfriendAndNotifications));
        var alice = MakeUser("Alice");
        var bob = MakeUser("Bob");
        var carol = MakeUser("Carol");
        context.Users.AddRange(alice, bob, carol);
        await context.SaveChangesAsync();

        var notifSender = new TestRealtimeNotificationSender();
        var notifService = new NotificationService(context, notifSender, NullLogger<NotificationService>.Instance);
        var friendService = new FriendService(context, notifService);

        // Cannot friend self
        await Assert.ThrowsAsync<InvalidOperationException>(() => friendService.SendRequestAsync(alice.Id, alice.Id));

        // Alice sends request to Bob
        var req = await friendService.SendRequestAsync(alice.Id, bob.Id);
        Assert.Equal("Pending", req.Status);
        Assert.Equal("PendingSent", req.FriendshipStatus);

        // Duplicate request throws
        await Assert.ThrowsAsync<InvalidOperationException>(() => friendService.SendRequestAsync(alice.Id, bob.Id));

        // Notification FriendRequestReceived created for Bob with RelatedEntityId = friendshipId
        var bobNotifs = await notifService.GetByUserAsync(bob.Id, new PaginationParams());
        var receivedNotif = Assert.Single(bobNotifs.Items);
        Assert.Equal("FriendRequestReceived", receivedNotif.Type);
        Assert.Equal(req.Id, receivedNotif.RelatedEntityId);
        Assert.False(receivedNotif.IsRead);

        // Incoming & Outgoing lists
        var bobIncoming = await friendService.GetIncomingRequestsAsync(bob.Id, new PaginationParams());
        Assert.Single(bobIncoming.Items);
        Assert.Equal(alice.Id, bobIncoming.Items[0].User.Id);

        var aliceOutgoing = await friendService.GetOutgoingRequestsAsync(alice.Id, new PaginationParams());
        Assert.Single(aliceOutgoing.Items);
        Assert.Equal(bob.Id, aliceOutgoing.Items[0].User.Id);

        // Alice cannot accept her own sent request
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => friendService.AcceptRequestAsync(alice.Id, req.Id));

        // Bob accepts request -> marks original notification read + sends FriendRequestAccepted to Alice
        var accepted = await friendService.AcceptRequestAsync(bob.Id, req.Id);
        Assert.Equal("Accepted", accepted.Status);
        Assert.Equal("Accepted", accepted.FriendshipStatus);
        Assert.NotNull(accepted.AcceptedAt);

        var bobNotifsAfter = await notifService.GetByUserAsync(bob.Id, new PaginationParams());
        Assert.True(bobNotifsAfter.Items[0].IsRead);

        var aliceNotifs = await notifService.GetByUserAsync(alice.Id, new PaginationParams());
        var acceptedNotif = Assert.Single(aliceNotifs.Items);
        Assert.Equal("FriendRequestAccepted", acceptedNotif.Type);
        Assert.Equal(bob.Id, acceptedNotif.RelatedEntityId);

        // Accepted friends list
        var aliceFriends = await friendService.GetFriendsAsync(alice.Id, null, new PaginationParams());
        Assert.Single(aliceFriends.Items);
        Assert.Equal(bob.Id, aliceFriends.Items[0].Id);

        // Unfriend
        await friendService.UnfriendAsync(alice.Id, bob.Id);
        var aliceFriendsAfter = await friendService.GetFriendsAsync(alice.Id, null, new PaginationParams());
        Assert.Empty(aliceFriendsAfter.Items);

        // Cancel outgoing request & Reject incoming request
        var req2 = await friendService.SendRequestAsync(alice.Id, carol.Id);
        await friendService.CancelRequestAsync(alice.Id, carol.Id);
        Assert.Empty((await friendService.GetOutgoingRequestsAsync(alice.Id, new PaginationParams())).Items);

        var req3 = await friendService.SendRequestAsync(carol.Id, alice.Id);
        await friendService.RejectRequestAsync(alice.Id, req3.Id);
        Assert.Empty((await friendService.GetIncomingRequestsAsync(alice.Id, new PaginationParams())).Items);

        // Reverse pending request auto-accepts when target sends back
        var req4 = await friendService.SendRequestAsync(carol.Id, alice.Id);
        var autoAccepted = await friendService.SendRequestAsync(alice.Id, carol.Id);
        Assert.Equal(req4.Id, autoAccepted.Id);
        Assert.Equal("Accepted", autoAccepted.Status);
    }

    [Fact]
    public async Task UserProfileAndSearch_PopulateFriendCountFriendshipStatusAndRequestId()
    {
        using var context = TestDbContextFactory.Create(nameof(UserProfileAndSearch_PopulateFriendCountFriendshipStatusAndRequestId));
        var me = MakeUser("MeProfile");
        var friend = MakeUser("FriendProfile");
        var pendingSent = MakeUser("SentProfile");
        var pendingReceived = MakeUser("RecvProfile");
        var stranger = MakeUser("StrangerProfile");
        context.Users.AddRange(me, friend, pendingSent, pendingReceived, stranger);

        var fAccepted = new Friendship { RequesterId = me.Id, AddresseeId = friend.Id, Status = FriendshipStatus.Accepted, AcceptedAt = DateTime.UtcNow };
        var fSent = new Friendship { RequesterId = me.Id, AddresseeId = pendingSent.Id, Status = FriendshipStatus.Pending };
        var fRecv = new Friendship { RequesterId = pendingReceived.Id, AddresseeId = me.Id, Status = FriendshipStatus.Pending };
        context.Friendships.AddRange(fAccepted, fSent, fRecv);
        await context.SaveChangesAsync();

        var userService = new UserService(context);
        var friendProfile = await userService.GetPublicProfileAsync(friend.Id, me.Id);
        Assert.Equal(1, friendProfile.FriendCount);
        Assert.Equal("Accepted", friendProfile.FriendshipStatus);
        Assert.Equal(fAccepted.Id, friendProfile.FriendRequestId);

        var sentProfile = await userService.GetPublicProfileAsync(pendingSent.Id, me.Id);
        Assert.Equal("PendingSent", sentProfile.FriendshipStatus);
        Assert.Equal(fSent.Id, sentProfile.FriendRequestId);

        var recvProfile = await userService.GetPublicProfileAsync(pendingReceived.Id, me.Id);
        Assert.Equal("PendingReceived", recvProfile.FriendshipStatus);
        Assert.Equal(fRecv.Id, recvProfile.FriendRequestId);

        var strangerProfile = await userService.GetPublicProfileAsync(stranger.Id, me.Id);
        Assert.Equal("None", strangerProfile.FriendshipStatus);
        Assert.Null(strangerProfile.FriendRequestId);

        var friendUserDto = await userService.GetByIdAsync(friend.Id, me.Id);
        Assert.Equal(1, friendUserDto.FriendCount);
        Assert.Equal("Accepted", friendUserDto.FriendshipStatus);
        Assert.Equal(fAccepted.Id, friendUserDto.FriendRequestId);

        var searchService = new SearchService(context);
        var searchResult = await searchService.UnifiedSearchAsync(new UnifiedSearchParams { Q = "Profile", Type = "users" }, me.Id);
        var searchedFriend = Assert.Single(searchResult.Users.Items, u => u.Id == friend.Id);
        Assert.Equal(1, searchedFriend.FriendCount);
        Assert.Equal("Accepted", searchedFriend.FriendshipStatus);
        Assert.Equal(fAccepted.Id, searchedFriend.FriendRequestId);

        var searchedRecv = Assert.Single(searchResult.Users.Items, u => u.Id == pendingReceived.Id);
        Assert.Equal("PendingReceived", searchedRecv.FriendshipStatus);
        Assert.Equal(fRecv.Id, searchedRecv.FriendRequestId);
    }

    [Fact]
    public async Task ConversationAndPresencePrivacy_HidesOnlineAndLastSeenForNonFriends_BroadcastsOnlyToAcceptedFriends()
    {
        var alice = await CreateApiUserAsync("privA", "Alice Priv");
        var friendBob = await CreateApiUserAsync("privB", "Bob Friend");
        var strangerEve = await CreateApiUserAsync("privE", "Eve Stranger");

        using var aliceClient = alice.Client;
        using var bobClient = friendBob.Client;
        using var eveClient = strangerEve.Client;

        // Alice <-> Bob are Accepted friends; Alice <-> Eve are NOT friends (even if mutual follow + direct conversation)
        var sendRes = await aliceClient.PostAsync($"/api/friends/request/{friendBob.UserId}", null);
        sendRes.EnsureSuccessStatusCode();
        var reqDto = (await sendRes.Content.ReadFromJsonAsync<ApiResponse<FriendRequestDto>>())!.Data!;
        var acceptRes = await bobClient.PostAsync($"/api/friends/requests/{reqDto.Id}/accept", null);
        acceptRes.EnsureSuccessStatusCode();

        // Connect Bob and Eve to ChatHub so they can listen for UserPresenceChanged
        var bobHub = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, $"/hubs/chat?access_token={friendBob.Token}"), o =>
            {
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        var eveHub = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, $"/hubs/chat?access_token={strangerEve.Token}"), o =>
            {
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        var bobSawAliceOnline = new TaskCompletionSource<UserPresenceDto>();
        var eveSawAliceOnline = new TaskCompletionSource<UserPresenceDto>();
        bobHub.On<UserPresenceDto>("UserPresenceChanged", p =>
        {
            if (p.UserId == alice.UserId && p.IsOnline)
                bobSawAliceOnline.TrySetResult(p);
        });
        eveHub.On<UserPresenceDto>("UserPresenceChanged", p =>
        {
            if (p.UserId == alice.UserId && p.IsOnline)
                eveSawAliceOnline.TrySetResult(p);
        });

        await bobHub.StartAsync();
        await eveHub.StartAsync();

        var aliceHub = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, $"/hubs/chat?access_token={alice.Token}"), o =>
            {
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        try
        {
            await aliceHub.StartAsync();

            // Bob (Accepted friend) MUST receive Alice's UserPresenceChanged
            var bobWinner = await Task.WhenAny(bobSawAliceOnline.Task, Task.Delay(5000));
            Assert.Equal(bobSawAliceOnline.Task, bobWinner);

            // Eve (stranger) MUST NOT receive Alice's UserPresenceChanged
            var eveWinner = await Task.WhenAny(eveSawAliceOnline.Task, Task.Delay(500));
            Assert.NotEqual(eveSawAliceOnline.Task, eveWinner);

            // Eve creates Direct conversation with Alice -> Alice's IsOnline and LastSeenAt must be hidden!
            var convRes = await eveClient.PostAsJsonAsync("/api/conversations", new CreateConversationRequest { ParticipantId = alice.UserId });
            convRes.EnsureSuccessStatusCode();
            var conv = (await convRes.Content.ReadFromJsonAsync<ApiResponse<ConversationDto>>())!.Data!;
            Assert.False(conv.IsFriend);
            Assert.Equal("None", conv.FriendshipStatus);
            var aliceInConv = Assert.Single(conv.Members, m => m.UserId == alice.UserId);
            Assert.False(aliceInConv.IsOnline);
            Assert.Null(aliceInConv.LastSeenAt);

            // GET /api/conversations/{id} must also hide Alice's presence for stranger Eve!
            var getConvRes = await eveClient.GetAsync($"/api/conversations/{conv.Id}");
            getConvRes.EnsureSuccessStatusCode();
            var convById = (await getConvRes.Content.ReadFromJsonAsync<ApiResponse<ConversationDto>>())!.Data!;
            Assert.False(convById.IsFriend);
            var aliceInConvById = Assert.Single(convById.Members, m => m.UserId == alice.UserId);
            Assert.False(aliceInConvById.IsOnline);
            Assert.Null(aliceInConvById.LastSeenAt);

            // Batch presence by Eve for [alice, eve] -> alice hidden, eve (self) visible
            var batchRes = await eveClient.PostAsJsonAsync("/api/presence/batch", new BatchPresenceRequest
            {
                UserIds = new List<Guid> { alice.UserId, strangerEve.UserId }
            });
            batchRes.EnsureSuccessStatusCode();
            var batch = (await batchRes.Content.ReadFromJsonAsync<ApiResponse<List<UserPresenceStatusDto>>>())!.Data!;
            var aliceBatch = Assert.Single(batch, b => b.UserId == alice.UserId);
            Assert.False(aliceBatch.IsOnline);
            Assert.Null(aliceBatch.LastSeenAt);
            var eveSelfBatch = Assert.Single(batch, b => b.UserId == strangerEve.UserId);
            Assert.True(eveSelfBatch.IsOnline);
        }
        finally
        {
            await aliceHub.DisposeAsync();
            await bobHub.DisposeAsync();
            await eveHub.DisposeAsync();
        }
    }

    [Fact]
    public async Task FriendsController_HttpEndpoints_AndEmailLogin_WorkEndToEnd()
    {
        var u1 = await CreateApiUserAsync("fhttp1", "Friend Http 1");
        var u2 = await CreateApiUserAsync("fhttp2", "Friend Http 2");
        using var c1 = u1.Client;
        using var c2 = u2.Client;

        // Verify email login works over HTTP /api/auth/login
        string u1Email;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MySocialAppDbContext>();
            u1Email = (await db.Users.FirstAsync(u => u.Id == u1.UserId)).Email;
        }
        using var anon = _factory.CreateClient();
        var emailLoginRes = await anon.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Identifier = $"  {u1Email.ToUpperInvariant()}  ",
            Password = "Password123!"
        });
        Assert.Equal(HttpStatusCode.OK, emailLoginRes.StatusCode);

        // Send request u1 -> u2
        var sendRes = await c1.PostAsync($"/api/friends/request/{u2.UserId}", null);
        Assert.Equal(HttpStatusCode.OK, sendRes.StatusCode);
        var reqDto = (await sendRes.Content.ReadFromJsonAsync<ApiResponse<FriendRequestDto>>())!.Data!;

        // Check outgoing for u1 and incoming for u2
        var outRes = await c1.GetFromJsonAsync<ApiResponse<PagedResult<FriendRequestDto>>>("/api/friends/requests/outgoing");
        Assert.Single(outRes!.Data!.Items);
        var inRes = await c2.GetFromJsonAsync<ApiResponse<PagedResult<FriendRequestDto>>>("/api/friends/requests/incoming");
        Assert.Single(inRes!.Data!.Items);

        // Reject by u2
        var rejectRes = await c2.PostAsync($"/api/friends/requests/{reqDto.Id}/reject", null);
        Assert.Equal(HttpStatusCode.OK, rejectRes.StatusCode);

        // Send again and cancel by u1
        var sendRes2 = await c1.PostAsync($"/api/friends/request/{u2.UserId}", null);
        Assert.Equal(HttpStatusCode.OK, sendRes2.StatusCode);
        var cancelRes = await c1.DeleteAsync($"/api/friends/request/{u2.UserId}");
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);

        // Send again, accept by u2, list friends, unfriend
        var sendRes3 = await c1.PostAsync($"/api/friends/request/{u2.UserId}", null);
        var req3 = (await sendRes3.Content.ReadFromJsonAsync<ApiResponse<FriendRequestDto>>())!.Data!;
        var acceptRes = await c2.PostAsync($"/api/friends/requests/{req3.Id}/accept", null);
        Assert.Equal(HttpStatusCode.OK, acceptRes.StatusCode);

        var friendsRes = await c1.GetFromJsonAsync<ApiResponse<PagedResult<FriendDto>>>("/api/friends");
        Assert.Single(friendsRes!.Data!.Items);
        Assert.Equal(u2.UserId, friendsRes.Data.Items[0].Id);

        var unfriendRes = await c1.DeleteAsync($"/api/friends/{u2.UserId}");
        Assert.Equal(HttpStatusCode.OK, unfriendRes.StatusCode);

        var friendsAfterRes = await c1.GetFromJsonAsync<ApiResponse<PagedResult<FriendDto>>>("/api/friends");
        Assert.Empty(friendsAfterRes!.Data!.Items);
    }
}
