using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MySocialApp.Application.DTOs.Auth;
using MySocialApp.Application.DTOs.Chat;
using MySocialApp.Application.DTOs.Common;
using MySocialApp.Application.DTOs.Users;
using MySocialApp.Application.Services;
using MySocialApp.Domain.Entities;
using MySocialApp.Domain.Enums;
using MySocialApp.Infrastructure.Data;
using MySocialApp.Infrastructure.Services;

namespace MySocialApp.Tests;

public class AutoReplyTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public AutoReplyTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    private static User MakeUser(string name, bool isActive = true) => new()
    {
        Id = Guid.NewGuid(),
        Username = $"ar_{name}_{Guid.NewGuid():N}"[..16],
        Email = $"{name}_{Guid.NewGuid():N}@autoreply.local",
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
                Email = $"{username}@autoreply.local",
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
    public async Task AutoReply_FirstMessageTakesPriorityOverOffline_AndDoesNotRepeat()
    {
        using var context = TestDbContextFactory.Create(nameof(AutoReply_FirstMessageTakesPriorityOverOffline_AndDoesNotRepeat));
        var alice = MakeUser("Alice");
        var bob = MakeUser("Bob");
        context.Users.AddRange(alice, bob);

        var conv = new Conversation { Id = Guid.NewGuid(), Type = ConversationType.Direct };
        conv.Members.Add(new ConversationMember { ConversationId = conv.Id, UserId = alice.Id });
        conv.Members.Add(new ConversationMember { ConversationId = conv.Id, UserId = bob.Id });
        context.Conversations.Add(conv);
        await context.SaveChangesAsync();

        var presence = new InMemoryUserPresenceService(NullLogger<InMemoryUserPresenceService>.Instance);
        // Bob is offline
        var autoReplyService = new AutoReplyService(context, presence);
        await autoReplyService.UpdateSettingsAsync(bob.Id, new UpdateAutoReplySettingsRequest
        {
            EnableFirstMessageReply = true,
            FirstMessageContent = "Welcome first message!",
            EnableOfflineReply = true,
            OfflineMessageContent = "Currently offline!",
            OfflineCooldownMinutes = 30,
            Audience = "All"
        });

        var chatService = new ChatService(context, presence);

        // Alice sends first message -> should trigger ONLY FirstMessage (not Offline too!)
        var msg1 = await chatService.SendMessageAsync(conv.Id, alice.Id, new SendMessageRequest { Content = "Hi Bob" });
        var reply1 = await autoReplyService.TryGenerateAutoReplyAsync(conv.Id, msg1.Id);
        Assert.NotNull(reply1);
        Assert.True(reply1!.IsAutoReply);
        Assert.Equal(bob.Id, reply1.SenderId);
        Assert.Equal("Welcome first message!", reply1.Content);

        // Sending auto-reply must NOT trigger another auto-reply
        var loopReply = await autoReplyService.TryGenerateAutoReplyAsync(conv.Id, reply1.Id);
        Assert.Null(loopReply);

        // Alice sends second message -> FirstMessage already logged, so now Offline triggers!
        var msg2 = await chatService.SendMessageAsync(conv.Id, alice.Id, new SendMessageRequest { Content = "Are you there?" });
        var reply2 = await autoReplyService.TryGenerateAutoReplyAsync(conv.Id, msg2.Id);
        Assert.NotNull(reply2);
        Assert.True(reply2!.IsAutoReply);
        Assert.Equal("Currently offline!", reply2.Content);

        // Alice sends third message immediately -> Offline cooldown (30m) suppresses it
        var msg3 = await chatService.SendMessageAsync(conv.Id, alice.Id, new SendMessageRequest { Content = "Ping again" });
        var reply3 = await autoReplyService.TryGenerateAutoReplyAsync(conv.Id, msg3.Id);
        Assert.Null(reply3);

        // Bob sends a real (non-auto) message -> resets Offline cooldown!
        await chatService.SendMessageAsync(conv.Id, bob.Id, new SendMessageRequest { Content = "Hey, back briefly!" });

        // Alice sends fourth message while Bob is offline -> Offline triggers again
        var msg4 = await chatService.SendMessageAsync(conv.Id, alice.Id, new SendMessageRequest { Content = "Cool!" });
        var reply4 = await autoReplyService.TryGenerateAutoReplyAsync(conv.Id, msg4.Id);
        Assert.NotNull(reply4);
        Assert.Equal("Currently offline!", reply4!.Content);
    }

    [Fact]
    public async Task AutoReply_RespectsAudience_OnlineStatus_AndDirectOnly()
    {
        using var context = TestDbContextFactory.Create(nameof(AutoReply_RespectsAudience_OnlineStatus_AndDirectOnly));
        var sender = MakeUser("Sender");
        var friendReceiver = MakeUser("FriendReceiver");
        var strangerReceiver = MakeUser("StrangerReceiver");
        context.Users.AddRange(sender, friendReceiver, strangerReceiver);
        context.Follows.Add(new Follow { FollowerId = sender.Id, FollowingId = strangerReceiver.Id });
        context.Friendships.Add(new Friendship
        {
            RequesterId = sender.Id,
            AddresseeId = friendReceiver.Id,
            Status = FriendshipStatus.Accepted,
            AcceptedAt = DateTime.UtcNow
        });

        var convFriend = new Conversation { Id = Guid.NewGuid(), Type = ConversationType.Direct };
        convFriend.Members.Add(new ConversationMember { ConversationId = convFriend.Id, UserId = sender.Id });
        convFriend.Members.Add(new ConversationMember { ConversationId = convFriend.Id, UserId = friendReceiver.Id });

        var convStranger = new Conversation { Id = Guid.NewGuid(), Type = ConversationType.Direct };
        convStranger.Members.Add(new ConversationMember { ConversationId = convStranger.Id, UserId = sender.Id });
        convStranger.Members.Add(new ConversationMember { ConversationId = convStranger.Id, UserId = strangerReceiver.Id });

        var convGroup = new Conversation { Id = Guid.NewGuid(), Type = ConversationType.Group, Name = "Test Group" };
        convGroup.Members.Add(new ConversationMember { ConversationId = convGroup.Id, UserId = sender.Id });
        convGroup.Members.Add(new ConversationMember { ConversationId = convGroup.Id, UserId = friendReceiver.Id });

        context.Conversations.AddRange(convFriend, convStranger, convGroup);
        await context.SaveChangesAsync();

        var presence = new InMemoryUserPresenceService(NullLogger<InMemoryUserPresenceService>.Instance);
        var autoReplyService = new AutoReplyService(context, presence);
        var chatService = new ChatService(context, presence);

        // friendReceiver allows StrangersOnly -> should NOT reply to sender (who is a friend)
        await autoReplyService.UpdateSettingsAsync(friendReceiver.Id, new UpdateAutoReplySettingsRequest
        {
            EnableFirstMessageReply = true,
            FirstMessageContent = "Stranger only!",
            Audience = "StrangersOnly"
        });
        var mFriend = await chatService.SendMessageAsync(convFriend.Id, sender.Id, new SendMessageRequest { Content = "Hi friend" });
        Assert.Null(await autoReplyService.TryGenerateAutoReplyAsync(convFriend.Id, mFriend.Id));

        // Group conversation -> NEVER auto-reply
        await autoReplyService.UpdateSettingsAsync(friendReceiver.Id, new UpdateAutoReplySettingsRequest
        {
            EnableFirstMessageReply = true,
            FirstMessageContent = "All!",
            Audience = "All"
        });
        var mGroup = await chatService.SendMessageAsync(convGroup.Id, sender.Id, new SendMessageRequest { Content = "Hi group" });
        Assert.Null(await autoReplyService.TryGenerateAutoReplyAsync(convGroup.Id, mGroup.Id));

        // strangerReceiver allows FriendsOnly -> should NOT reply to sender (who is only a follower, not a friend)
        await autoReplyService.UpdateSettingsAsync(strangerReceiver.Id, new UpdateAutoReplySettingsRequest
        {
            EnableOfflineReply = true,
            OfflineMessageContent = "Friends only!",
            OfflineCooldownMinutes = 30,
            Audience = "FriendsOnly"
        });
        var mStranger = await chatService.SendMessageAsync(convStranger.Id, sender.Id, new SendMessageRequest { Content = "Hi" });
        Assert.Null(await autoReplyService.TryGenerateAutoReplyAsync(convStranger.Id, mStranger.Id));

        // Online receiver does NOT trigger Offline reply
        await autoReplyService.UpdateSettingsAsync(strangerReceiver.Id, new UpdateAutoReplySettingsRequest
        {
            EnableOfflineReply = true,
            OfflineMessageContent = "Offline!",
            OfflineCooldownMinutes = 30,
            Audience = "All"
        });
        await presence.UserConnectedAsync(strangerReceiver.Id, "conn-online");
        var mStranger2 = await chatService.SendMessageAsync(convStranger.Id, sender.Id, new SendMessageRequest { Content = "Online?" });
        Assert.Null(await autoReplyService.TryGenerateAutoReplyAsync(convStranger.Id, mStranger2.Id));
    }

    [Fact]
    public async Task AutoReply_ApiEndpoints_AndRestAndSignalRSendMessage_BroadcastAutoReply()
    {
        var sender = await CreateApiUserAsync("arsend", "AR Sender");
        var receiver = await CreateApiUserAsync("arrecv", "AR Receiver");

        using var senderClient = sender.Client;
        using var receiverClient = receiver.Client;

        // Default GET settings
        var getDefaultRes = await receiverClient.GetAsync("/api/users/me/auto-reply");
        Assert.Equal(HttpStatusCode.OK, getDefaultRes.StatusCode);
        var defaultSettings = (await getDefaultRes.Content.ReadFromJsonAsync<ApiResponse<AutoReplySettingsDto>>())!.Data!;
        Assert.False(defaultSettings.EnableFirstMessageReply);
        Assert.False(defaultSettings.EnableOfflineReply);
        Assert.Equal(30, defaultSettings.OfflineCooldownMinutes);
        Assert.Equal("All", defaultSettings.Audience);

        // PUT settings
        var putRes = await receiverClient.PutAsJsonAsync("/api/users/me/auto-reply", new UpdateAutoReplySettingsRequest
        {
            EnableFirstMessageReply = true,
            FirstMessageContent = "Xin chào! Mình sẽ trả lời ngay.",
            EnableOfflineReply = true,
            OfflineMessageContent = "Hiện mình đang offline.",
            OfflineCooldownMinutes = 15,
            Audience = "All"
        });
        Assert.Equal(HttpStatusCode.OK, putRes.StatusCode);

        // Sender connects via SignalR to receive auto-reply in real time
        var senderHub = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, $"/hubs/chat?access_token={sender.Token}"), o =>
            {
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        var receivedMessages = new List<MessageDto>();
        var autoReplyTcs = new TaskCompletionSource<MessageDto>();
        senderHub.On<MessageDto>("ReceiveMessage", msg =>
        {
            receivedMessages.Add(msg);
            if (msg.IsAutoReply)
                autoReplyTcs.TrySetResult(msg);
        });

        await senderHub.StartAsync();

        try
        {
            var convRes = await senderClient.PostAsJsonAsync("/api/conversations", new CreateConversationRequest { ParticipantId = receiver.UserId });
            convRes.EnsureSuccessStatusCode();
            var conv = (await convRes.Content.ReadFromJsonAsync<ApiResponse<ConversationDto>>())!.Data!;
            await senderHub.InvokeAsync("JoinConversation", conv.Id);

            // Send via REST -> should receive FirstMessage auto-reply over SignalR
            var sendRestRes = await senderClient.PostAsJsonAsync($"/api/conversations/{conv.Id}/messages", new SendMessageRequest
            {
                Content = "Hello via REST!"
            });
            Assert.Equal(HttpStatusCode.Created, sendRestRes.StatusCode);

            var winner = await Task.WhenAny(autoReplyTcs.Task, Task.Delay(5000));
            Assert.Equal(autoReplyTcs.Task, winner);
            var autoMsg = await autoReplyTcs.Task;
            Assert.True(autoMsg.IsAutoReply);
            Assert.Equal("Xin chào! Mình sẽ trả lời ngay.", autoMsg.Content);
            Assert.Equal(receiver.UserId, autoMsg.SenderId);

            // Send second message via SignalR Hub -> should trigger Offline auto-reply!
            var offlineReplyTcs = new TaskCompletionSource<MessageDto>();
            senderHub.On<MessageDto>("ReceiveMessage", msg =>
            {
                if (msg.IsAutoReply && msg.Id != autoMsg.Id)
                    offlineReplyTcs.TrySetResult(msg);
            });

            await senderHub.InvokeAsync<MessageDto>("SendMessage", conv.Id, new SendMessageRequest
            {
                Content = "Hello via SignalR!"
            });

            var offlineWinner = await Task.WhenAny(offlineReplyTcs.Task, Task.Delay(5000));
            Assert.Equal(offlineReplyTcs.Task, offlineWinner);
            var offlineAutoMsg = await offlineReplyTcs.Task;
            Assert.True(offlineAutoMsg.IsAutoReply);
            Assert.Equal("Hiện mình đang offline.", offlineAutoMsg.Content);
        }
        finally
        {
            await senderHub.DisposeAsync();
        }
    }
}
