using Microsoft.EntityFrameworkCore;
using MySocialApp.Application.Interfaces;
using MySocialApp.Domain.Entities;

namespace MySocialApp.Infrastructure.Data;

public class MySocialAppDbContext : DbContext, IApplicationDbContext
{
    public MySocialAppDbContext(DbContextOptions<MySocialAppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Follow> Follows => Set<Follow>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<UserAutoReplySetting> UserAutoReplySettings => Set<UserAutoReplySetting>();
    public DbSet<AutoReplyLog> AutoReplyLogs => Set<AutoReplyLog>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostMedia> PostMedia => Set<PostMedia>();
    public DbSet<PostReaction> PostReactions => Set<PostReaction>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Shop> Shops => Set<Shop>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Voucher> Vouchers => Set<Voucher>();
    public DbSet<ShipperProfile> ShipperProfiles => Set<ShipperProfile>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationMember> ConversationMembers => Set<ConversationMember>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<MessageAttachment> MessageAttachments => Set<MessageAttachment>();
    public DbSet<MessageReaction> MessageReactions => Set<MessageReaction>();
    public DbSet<GroupJoinRequest> GroupJoinRequests => Set<GroupJoinRequest>();
    public DbSet<ChatPoll> ChatPolls => Set<ChatPoll>();
    public DbSet<ChatPollOption> ChatPollOptions => Set<ChatPollOption>();
    public DbSet<ChatPollVote> ChatPollVotes => Set<ChatPollVote>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<EmailOtp> EmailOtps => Set<EmailOtp>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<CallSession> CallSessions => Set<CallSession>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MySocialAppDbContext).Assembly);

        if (Database.IsNpgsql())
        {
            // Translate SQL Server-specific collations, bracket-quoted index filters, and check constraints to PostgreSQL
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    var collation = property.GetCollation();
                    if (!string.IsNullOrEmpty(collation) &&
                        collation.Contains("Latin1_General", StringComparison.OrdinalIgnoreCase))
                    {
                        property.SetCollation("C");
                    }
                }

                foreach (var index in entityType.GetIndexes())
                {
                    var filter = index.GetFilter();
                    if (!string.IsNullOrEmpty(filter) && filter.Contains('['))
                    {
                        index.SetFilter(filter.Replace('[', '"').Replace(']', '"'));
                    }
                }

                foreach (var checkConstraint in entityType.GetCheckConstraints().ToList())
                {
                    if (!string.IsNullOrEmpty(checkConstraint.Name) &&
                        !string.IsNullOrEmpty(checkConstraint.Sql) &&
                        checkConstraint.Sql.Contains('['))
                    {
                        var translatedSql = checkConstraint.Sql.Replace('[', '"').Replace(']', '"');
                        var name = checkConstraint.Name;
                        entityType.RemoveCheckConstraint(name);
                        entityType.AddCheckConstraint(name, translatedSql);
                    }
                }
            }
        }
    }

    public override int SaveChanges()
    {
        UpdateTimestamps();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        UpdateTimestamps();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void UpdateTimestamps()
    {
        var entries = ChangeTracker.Entries()
            .Where(e => e.Entity is Domain.Common.BaseEntity && (e.State == EntityState.Modified));

        foreach (var entry in entries)
        {
            ((Domain.Common.BaseEntity)entry.Entity).UpdatedAt = DateTime.UtcNow;
        }
    }
}
