using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using MySocialApp.Api.Services;
using MySocialApp.Application.Interfaces;
using MySocialApp.Application.Options;
using MySocialApp.Application.Services;
using MySocialApp.Infrastructure.Data;
using MySocialApp.Infrastructure.Services;
using Npgsql;

namespace MySocialApp.Api.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var rawConnectionString = configuration.GetConnectionString("DefaultConnection")
            ?? configuration["DATABASE_URL"]
            ?? throw new InvalidOperationException("Database connection string is not configured.");

        var provider = configuration["Database:Provider"];
        var isPostgres = string.Equals(provider, "PostgreSQL", StringComparison.OrdinalIgnoreCase)
            || string.Equals(provider, "Postgres", StringComparison.OrdinalIgnoreCase)
            || string.Equals(provider, "Npgsql", StringComparison.OrdinalIgnoreCase)
            || rawConnectionString.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            || rawConnectionString.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase);

        if (isPostgres)
        {
            var npgsqlConnectionString = NormalizePostgresConnectionString(rawConnectionString);
            services.AddDbContext<MySocialAppDbContext>(options =>
                options.UseNpgsql(npgsqlConnectionString));
        }
        else
        {
            services.AddDbContext<MySocialAppDbContext>(options =>
                options.UseSqlServer(rawConnectionString));
        }

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<MySocialAppDbContext>());

        return services;
    }

    private static string NormalizePostgresConnectionString(string connectionString)
    {
        if (!connectionString.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !connectionString.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return connectionString;
        }

        var uri = new Uri(connectionString);
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort ? 5432 : uri.Port,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty,
            SslMode = SslMode.Require
        };

        var query = uri.Query.TrimStart('?');
        if (!string.IsNullOrEmpty(query))
        {
            foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = pair.Split('=', 2);
                if (kv.Length != 2) continue;
                var key = Uri.UnescapeDataString(kv[0]).ToLowerInvariant();
                var value = Uri.UnescapeDataString(kv[1]);

                if (key == "sslmode" && Enum.TryParse<SslMode>(value, ignoreCase: true, out var sslMode))
                {
                    builder.SslMode = sslMode;
                }
                else if (key == "channel_binding" && Enum.TryParse<ChannelBinding>(value, ignoreCase: true, out var channelBinding))
                {
                    builder.ChannelBinding = channelBinding;
                }
            }
        }

        return builder.ConnectionString;
    }

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtKey = configuration["Jwt:Key"] ?? throw new InvalidOperationException("JWT Key not configured");

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = configuration["Jwt:Issuer"],
                ValidAudience = configuration["Jwt:Audience"],
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
            };

            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];
                    var path = context.HttpContext.Request.Path;
                    if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/chat"))
                    {
                        context.Token = accessToken;
                    }
                    return Task.CompletedTask;
                },
                OnTokenValidated = async context =>
                {
                    var userIdClaim = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                    var tokenVersionClaim = context.Principal?.FindFirstValue("token_version");

                    if (!Guid.TryParse(userIdClaim, out var userId) ||
                        !int.TryParse(tokenVersionClaim, out var tokenVersion))
                    {
                        context.Fail("Invalid token claims.");
                        return;
                    }

                    var dbContext = context.HttpContext.RequestServices.GetRequiredService<IApplicationDbContext>();
                    var userState = await dbContext.Users
                        .AsNoTracking()
                        .Where(u => u.Id == userId)
                        .Select(u => new { u.IsActive, u.TokenVersion })
                        .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                    if (userState == null || !userState.IsActive || userState.TokenVersion != tokenVersion)
                    {
                        context.Fail("Token has been revoked or user is inactive.");
                    }
                }
            };
        });

        services.AddAuthorization();

        return services;
    }

    public static IServiceCollection AddSwaggerDocumentation(this IServiceCollection services)
    {
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "MySocialApp API",
                Version = "v1",
                Description = "Social Network + Chat + E-Commerce API"
            });

            c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Description = "JWT Authorization header using the Bearer scheme. Enter 'Bearer' [space] and then your token.",
                Name = "Authorization",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.ApiKey,
                Scheme = "Bearer"
            });

            c.AddSecurityRequirement(_ => new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecuritySchemeReference("Bearer"),
                    new List<string>()
                }
            });
        });

        return services;
    }

    public static IServiceCollection AddApplicationServices(this IServiceCollection services, IConfiguration? configuration = null)
    {
        if (configuration != null)
        {
            services.Configure<MediaStorageOptions>(configuration.GetSection(MediaStorageOptions.SectionName));
            services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
            services.Configure<TurnOptions>(configuration.GetSection(TurnOptions.SectionName));
        }

        services.AddScoped<IEmailService, SmtpEmailService>();
        services.AddScoped<IOtpService, OtpService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IFriendService, FriendService>();
        services.AddScoped<IAutoReplyService, AutoReplyService>();
        services.AddScoped<IPostService, PostService>();
        services.AddScoped<IFeedService, FeedService>();
        services.AddScoped<ICommentService, CommentService>();
        services.AddScoped<IShopService, ShopService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IVoucherService, VoucherService>();
        services.AddScoped<IChatService, ChatService>();
        services.AddScoped<IGroupChatService, GroupChatService>();
        services.AddScoped<IChatMediaService, ChatMediaService>();
        services.AddScoped<IChatInteractionService, ChatInteractionService>();
        services.AddScoped<IPresenceQueryService, PresenceQueryService>();
        services.AddScoped<ICallService, CallService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IRevenueService, RevenueService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IShipperService, ShipperService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<IFileValidator, FileValidator>();
        services.AddScoped<IMediaProcessingService, MediaProcessingService>();
        services.AddScoped<IImageProcessingService, ImageProcessingService>();
        var storageProvider = configuration?[$"{MediaStorageOptions.SectionName}:Provider"];
        if (string.Equals(storageProvider, "R2", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(storageProvider, "S3", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IMediaStorageService, S3MediaStorageService>();
        }
        else
        {
            services.AddScoped<IMediaStorageService, LocalMediaStorageService>();
        }

        // Realtime notification sender
        services.AddScoped<IRealtimeNotificationSender, SignalRNotificationSender>();

        // Presence service is in-memory and shared across connections
        services.AddSingleton<IUserPresenceService, InMemoryUserPresenceService>();

        // Chatbot & Ollama services
        services.AddMemoryCache();
        if (configuration != null)
        {
            services.Configure<OllamaOptions>(configuration.GetSection(OllamaOptions.SectionName));
        }

        services.AddHttpClient<IOllamaClient, OllamaClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds);
            client.DefaultRequestHeaders.TryAddWithoutValidation("ngrok-skip-browser-warning", "true");

            if (!string.IsNullOrWhiteSpace(options.ApiKey))
            {
                var apiKey = options.ApiKey.Trim();
                client.DefaultRequestHeaders.TryAddWithoutValidation("X-API-Key", apiKey);
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            }
        });

        services.AddSingleton<IAppKnowledgeService, AppKnowledgeService>();
        services.AddScoped<IChatSessionService, ChatSessionService>();
        services.AddScoped<IChatbotService, ChatbotService>();

        // SignalR realtime service
        services.AddSignalR();

        return services;
    }
}
