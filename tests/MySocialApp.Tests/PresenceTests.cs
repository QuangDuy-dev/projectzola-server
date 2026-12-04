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
using MySocialApp.Application.DTOs.Common;
using MySocialApp.Application.DTOs.Presence;
using MySocialApp.Application.Services;
using MySocialApp.Domain.Entities;
using MySocialApp.Domain.Enums;
using MySocialApp.Infrastructure.Data;
using MySocialApp.Infrastructure.Services;

namespace MySocialApp.Tests;

public class PresenceTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public PresenceTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    private static User MakeUser(string name, bool isActive = true, DateTime? lastSeenAt = null) => new()
    {
        Id = Guid.NewGuid(),
        Username = $"p_{name}_{Guid.NewGuid():N}"[..16],
        Email = $"{name}_{Guid.NewGuid():N}@presence.local",
        DisplayName = name,
        IsActive = isActive,
        LastSeenAt = lastSeenAt
    };

    private async Task<(Guid UserId, string Token, HttpClient Client)> CreateAuthenticatedApiUserAsync(string prefix, string displayName)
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
                Email = $"{username}@presence.local",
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
            Username = username,
            Password = password
        });
        loginRes.EnsureSuccessStatusCode();
        var auth = (await loginRes.Content.ReadFromJsonAsync<ApiResponse<AuthResponse>>())!.Data!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (auth.User.Id, auth.AccessToken, client);
    }

    // =========================================================================
    // 1. UNIT TESTS: PresenceQueryService
    // =========================================================================

    [Fact]
    public async Task GetOnlineFriends_ReturnsOnlyAcceptedFriends_ExcludesMutualFollowDirectContactPendingAndInactive_SortsOnlineFirst()
    {
        using var context = TestDbContextFactory.Create(nameof(GetOnlineFriends_ReturnsOnlyAcceptedFriends_ExcludesMutualFollowDirectContactPendingAndInactive_SortsOnlineFirst));

        var now = DateTime.UtcNow;
        var me = MakeUser("Me");
        var friendOnline = MakeUser("Zebra Friend Online", lastSeenAt: now.AddMinutes(-30));
        var friendOfflineRecent = MakeUser("Alpha Friend Offline", lastSeenAt: now.AddMinutes(-5));
        var friendOfflineOld = MakeUser("Gamma Friend Offline", lastSeenAt: now.AddHours(-3));
        var mutualOnly = MakeUser("Mutual Only", lastSeenAt: now.AddMinutes(-1));
        var directOnly = MakeUser("Direct Only", lastSeenAt: now.AddMinutes(-1));
        var pendingFriend = MakeUser("Pending Friend");
        var oneWayFollowing = MakeUser("OneWay Outgoing");
        var inactiveFriend = MakeUser("Inactive Friend", isActive: false);

        context.Users.AddRange(
            me, friendOnline, friendOfflineRecent, friendOfflineOld,
            mutualOnly, directOnly, pendingFriend, oneWayFollowing, inactiveFriend);

        // Accepted friendships (both directions)
        context.Friendships.AddRange(
            new Friendship { RequesterId = me.Id, AddresseeId = friendOnline.Id, Status = FriendshipStatus.Accepted, AcceptedAt = now },
            new Friendship { RequesterId = friendOfflineRecent.Id, AddresseeId = me.Id, Status = FriendshipStatus.Accepted, AcceptedAt = now },
            new Friendship { RequesterId = me.Id, AddresseeId = friendOfflineOld.Id, Status = FriendshipStatus.Accepted, AcceptedAt = now },
            new Friendship { RequesterId = me.Id, AddresseeId = inactiveFriend.Id, Status = FriendshipStatus.Accepted, AcceptedAt = now },
            // Pending friendship must be excluded
            new Friendship { RequesterId = me.Id, AddresseeId = pendingFriend.Id, Status = FriendshipStatus.Pending }
        );

        // Mutual follows & 1-way follows (must be excluded without Accepted Friendship)
        context.Follows.AddRange(
            new Follow { FollowerId = me.Id, FollowingId = mutualOnly.Id },
            new Follow { FollowerId = mutualOnly.Id, FollowingId = me.Id },
            new Follow { FollowerId = me.Id, FollowingId = oneWayFollowing.Id }
        );

        // Direct conversation without Friendship (must be excluded)
        var directConv = new Conversation { Id = Guid.NewGuid(), Type = ConversationType.Direct };
        directConv.Members.Add(new ConversationMember { ConversationId = directConv.Id, UserId = me.Id });
        directConv.Members.Add(new ConversationMember { ConversationId = directConv.Id, UserId = directOnly.Id });
        context.Conversations.Add(directConv);

        await context.SaveChangesAsync();

        var presenceService = new InMemoryUserPresenceService(NullLogger<InMemoryUserPresenceService>.Instance);
        await presenceService.UserConnectedAsync(friendOnline.Id, "conn-1");
        await presenceService.UserConnectedAsync(mutualOnly.Id, "conn-2");
        await presenceService.UserConnectedAsync(directOnly.Id, "conn-3");
        await presenceService.UserConnectedAsync(pendingFriend.Id, "conn-4");
        await presenceService.UserConnectedAsync(inactiveFriend.Id, "conn-5");

        var queryService = new PresenceQueryService(context, presenceService);
        var friends = await queryService.GetOnlineFriendsAsync(me.Id);

        Assert.Equal(3, friends.Count);

        Assert.DoesNotContain(friends, f => f.UserId == mutualOnly.Id);
        Assert.DoesNotContain(friends, f => f.UserId == directOnly.Id);
        Assert.DoesNotContain(friends, f => f.UserId == pendingFriend.Id);
        Assert.DoesNotContain(friends, f => f.UserId == oneWayFollowing.Id);
        Assert.DoesNotContain(friends, f => f.UserId == inactiveFriend.Id);

        Assert.All(friends, f => Assert.Equal("Friend", f.Relationship));

        Assert.True(friends[0].IsOnline);
        Assert.Equal(friendOnline.Id, friends[0].UserId);

        Assert.False(friends[1].IsOnline);
        Assert.False(friends[2].IsOnline);
        Assert.Equal(friendOfflineRecent.Id, friends[1].UserId);
        Assert.Equal(friendOfflineOld.Id, friends[2].UserId);
    }

    [Fact]
    public async Task GetBatchPresence_DeduplicatesExcludesInactiveAndHidesNonFriends()
    {
        using var context = TestDbContextFactory.Create(nameof(GetBatchPresence_DeduplicatesExcludesInactiveAndHidesNonFriends));
        var lastSeen = DateTime.UtcNow.AddMinutes(-10);
        var me = MakeUser("MeBatch");
        var uOnlineFriend = MakeUser("OnlineFriend");
        var uOfflineFriend = MakeUser("OfflineFriend", lastSeenAt: lastSeen);
        var uOnlineStranger = MakeUser("OnlineStranger", lastSeenAt: lastSeen);
        var uInactiveFriend = MakeUser("InactiveFriend", isActive: false);
        context.Users.AddRange(me, uOnlineFriend, uOfflineFriend, uOnlineStranger, uInactiveFriend);

        context.Friendships.AddRange(
            new Friendship { RequesterId = me.Id, AddresseeId = uOnlineFriend.Id, Status = FriendshipStatus.Accepted, AcceptedAt = DateTime.UtcNow },
            new Friendship { RequesterId = uOfflineFriend.Id, AddresseeId = me.Id, Status = FriendshipStatus.Accepted, AcceptedAt = DateTime.UtcNow },
            new Friendship { RequesterId = me.Id, AddresseeId = uInactiveFriend.Id, Status = FriendshipStatus.Accepted, AcceptedAt = DateTime.UtcNow }
        );
        await context.SaveChangesAsync();

        var presenceService = new InMemoryUserPresenceService(NullLogger<InMemoryUserPresenceService>.Instance);
        await presenceService.UserConnectedAsync(uOnlineFriend.Id, "conn-a");
        await presenceService.UserConnectedAsync(uOnlineStranger.Id, "conn-b");

        var queryService = new PresenceQueryService(context, presenceService);
        var statuses = await queryService.GetBatchPresenceAsync(me.Id, new[]
        {
            uOnlineFriend.Id, uOnlineFriend.Id, Guid.Empty, uOfflineFriend.Id, uOnlineStranger.Id, uInactiveFriend.Id, Guid.NewGuid()
        });

        Assert.Equal(3, statuses.Count);
        var onlineDto = Assert.Single(statuses, s => s.UserId == uOnlineFriend.Id);
        Assert.True(onlineDto.IsOnline);

        var offlineDto = Assert.Single(statuses, s => s.UserId == uOfflineFriend.Id);
        Assert.False(offlineDto.IsOnline);
        Assert.Equal(lastSeen, offlineDto.LastSeenAt);

        var strangerDto = Assert.Single(statuses, s => s.UserId == uOnlineStranger.Id);
        Assert.False(strangerDto.IsOnline);
        Assert.Null(strangerDto.LastSeenAt);
    }

    [Fact]
    public async Task UpdateLastSeenAsync_PersistsUtcTimestamp_AndIgnoresUnknownUser()
    {
        using var context = TestDbContextFactory.Create(nameof(UpdateLastSeenAsync_PersistsUtcTimestamp_AndIgnoresUnknownUser));
        var user = MakeUser("SeenUser", lastSeenAt: null);
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var presenceService = new InMemoryUserPresenceService(NullLogger<InMemoryUserPresenceService>.Instance);
        var queryService = new PresenceQueryService(context, presenceService);

        Assert.Null(user.LastSeenAt);

        var before = DateTime.UtcNow.AddSeconds(-1);
        await queryService.UpdateLastSeenAsync(user.Id);
        var after = DateTime.UtcNow.AddSeconds(1);

        var reloaded = await context.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
        Assert.NotNull(reloaded.LastSeenAt);
        Assert.InRange(reloaded.LastSeenAt!.Value, before, after);

        // Missing user does not throw
        var ex = await Record.ExceptionAsync(() => queryService.UpdateLastSeenAsync(Guid.NewGuid()));
        Assert.Null(ex);
    }

    // =========================================================================
    // 2. END-TO-END HTTP + SIGNALR PRESENCE INTEGRATION TESTS
    // =========================================================================

    [Fact]
    public async Task Api_PresenceBatchAndOnlineFriends_AndHubDisconnectUpdatesLastSeen()
    {
        var me = await CreateAuthenticatedApiUserAsync("prme", "Presence Me");
        var mutual = await CreateAuthenticatedApiUserAsync("prmut", "Presence Mutual");
        var direct = await CreateAuthenticatedApiUserAsync("prdir", "Presence Direct");
        var oneWay = await CreateAuthenticatedApiUserAsync("prow", "Presence OneWay");

        using var meClient = me.Client;
        using var mutualClient = mutual.Client;
        using var directClient = direct.Client;
        using var oneWayClient = oneWay.Client;

        // Seed relationships directly in DB:
        // - Accepted friend: me <-> friendUser
        // - Mutual follow only: me <-> mutual (NOT friend!)
        // - Direct conversation only: me <-> direct (NOT friend!)
        // - 1-way follow: me -> oneWay (NOT friend!)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MySocialAppDbContext>();
            db.Friendships.Add(new Friendship
            {
                RequesterId = me.UserId,
                AddresseeId = mutual.UserId,
                Status = FriendshipStatus.Accepted,
                AcceptedAt = DateTime.UtcNow
            });
            db.Follows.AddRange(
                new Follow { FollowerId = me.UserId, FollowingId = mutual.UserId },
                new Follow { FollowerId = mutual.UserId, FollowingId = me.UserId },
                new Follow { FollowerId = me.UserId, FollowingId = oneWay.UserId }
            );
            var directConv = new Conversation { Type = ConversationType.Direct, IsInviteLinkEnabled = false };
            directConv.Members.Add(new ConversationMember { UserId = me.UserId, Role = ConversationMemberRole.Member });
            directConv.Members.Add(new ConversationMember { UserId = direct.UserId, Role = ConversationMemberRole.Member });
            db.Conversations.Add(directConv);
            await db.SaveChangesAsync();
        }

        // Connect 'mutual' (Accepted friend) and 'direct' (non-friend) to ChatHub so both are ONLINE
        var mutualHub = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, $"/hubs/chat?access_token={mutual.Token}"), options =>
            {
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        var directHub = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, $"/hubs/chat?access_token={direct.Token}"), options =>
            {
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        await mutualHub.StartAsync();
        await directHub.StartAsync();

        try
        {
            // 1. GET /api/presence/online-friends -> ONLY Accepted friend (mutual) returned
            var friendsRes = await meClient.GetAsync("/api/presence/online-friends");
            Assert.Equal(HttpStatusCode.OK, friendsRes.StatusCode);
            var friends = (await friendsRes.Content.ReadFromJsonAsync<ApiResponse<List<OnlineFriendDto>>>())!.Data!;

            Assert.Single(friends);
            Assert.DoesNotContain(friends, f => f.UserId == oneWay.UserId);
            Assert.DoesNotContain(friends, f => f.UserId == direct.UserId);

            Assert.Equal(mutual.UserId, friends[0].UserId);
            Assert.True(friends[0].IsOnline);
            Assert.Equal("Friend", friends[0].Relationship);

            // 2. POST /api/presence/batch -> friend is online, non-friend (direct) forced offline + null LastSeenAt
            var batchRes = await meClient.PostAsJsonAsync("/api/presence/batch", new BatchPresenceRequest
            {
                UserIds = new List<Guid> { mutual.UserId, direct.UserId }
            });
            Assert.Equal(HttpStatusCode.OK, batchRes.StatusCode);
            var batch = (await batchRes.Content.ReadFromJsonAsync<ApiResponse<List<UserPresenceStatusDto>>>())!.Data!;
            Assert.Equal(2, batch.Count);
            Assert.True(batch.Single(x => x.UserId == mutual.UserId).IsOnline);
            var directBatch = batch.Single(x => x.UserId == direct.UserId);
            Assert.False(directBatch.IsOnline);
            Assert.Null(directBatch.LastSeenAt);
        }
        finally
        {
            await directHub.StopAsync();
            await directHub.DisposeAsync();
            await mutualHub.StopAsync();
            await mutualHub.DisposeAsync();
        }

        // 3. After disconnect, ChatHub.OnDisconnectedAsync persists User.LastSeenAt and marks user offline
        UserPresenceStatusDto? mutualAfter = null;
        for (int attempt = 0; attempt < 25; attempt++)
        {
            var pollRes = await meClient.PostAsJsonAsync("/api/presence/batch", new BatchPresenceRequest
            {
                UserIds = new List<Guid> { mutual.UserId }
            });
            pollRes.EnsureSuccessStatusCode();
            var list = (await pollRes.Content.ReadFromJsonAsync<ApiResponse<List<UserPresenceStatusDto>>>())!.Data!;
            mutualAfter = list.SingleOrDefault(x => x.UserId == mutual.UserId);
            if (mutualAfter is { IsOnline: false, LastSeenAt: not null })
                break;

            await Task.Delay(100);
        }

        Assert.NotNull(mutualAfter);
        Assert.False(mutualAfter!.IsOnline);
        Assert.NotNull(mutualAfter.LastSeenAt);

        // 4. Empty batch returns 200 OK empty list & unauthenticated returns 401
        var emptyBatchRes = await meClient.PostAsJsonAsync("/api/presence/batch", new BatchPresenceRequest { UserIds = new List<Guid>() });
        Assert.Equal(HttpStatusCode.OK, emptyBatchRes.StatusCode);
        var emptyList = (await emptyBatchRes.Content.ReadFromJsonAsync<ApiResponse<List<UserPresenceStatusDto>>>())!.Data!;
        Assert.Empty(emptyList);

        using var anonClient = _factory.CreateClient();
        var unauthRes = await anonClient.GetAsync("/api/presence/online-friends");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);
    }
}
