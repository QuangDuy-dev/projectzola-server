using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using MySocialApp.Api.Extensions;
using MySocialApp.Api.Hubs;
using MySocialApp.Api.Middleware;
using MySocialApp.Application.Interfaces;
using MySocialApp.Application.Options;
using MySocialApp.Infrastructure.Data;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// Honor Railway / cloud container PORT environment variable over appsettings.json "Urls"
var cloudPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(cloudPort))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{cloudPort.Trim()}");
}

// Enable running as a Windows Service
builder.Host.UseWindowsService();

const string PlaceholderJwtKey = "MySocialAppDevPlaceholderKeyAtLeast32CharactersLong!";
var jwtKey = builder.Configuration["Jwt:Key"];
if (builder.Environment.IsProduction() &&
    (string.IsNullOrWhiteSpace(jwtKey) || jwtKey == PlaceholderJwtKey))
{
    throw new InvalidOperationException("Production Jwt:Key must be configured and must not use the development placeholder.");
}

// Add services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddSwaggerDocumentation();
builder.Services.AddApplicationServices(builder.Configuration);
builder.Services.AddHostedService<MySocialApp.Api.Services.ChatbotWarmupHostedService>();
builder.Services.PostConfigure<MediaStorageOptions>(options =>
{
    options.RootPath = MediaStorageOptions.ResolveRootPath(options.RootPath, builder.Environment.ContentRootPath);
});

// CORS - restrict to configured origins in production, allow all in local development
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()?
    .Where(o => !string.IsNullOrWhiteSpace(o))
    .Select(o => o.Trim().TrimEnd('/'))
    .ToArray();

if ((allowedOrigins is null || allowedOrigins.Length == 0) && !builder.Environment.IsDevelopment())
{
    allowedOrigins = ["https://projectzola-frontend.qduy173.workers.dev"];
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        if (allowedOrigins is { Length: > 0 })
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyMethod()
                  .AllowAnyHeader()
                  .AllowCredentials();
        }
        else
        {
            policy.SetIsOriginAllowed(_ => true)
                  .AllowAnyMethod()
                  .AllowAnyHeader()
                  .AllowCredentials();
        }
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

// Seed database & apply migrations
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<MySocialAppDbContext>();
    if (context.Database.IsNpgsql())
    {
        // One-time safe baseline for Neon databases created earlier via EnsureCreated()
        // so switching to EF Core Migrations preserves all existing tables and data.
        context.Database.ExecuteSqlRaw("""
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM information_schema.tables
                    WHERE table_schema = 'public' AND table_name = 'Users'
                ) AND NOT EXISTS (
                    SELECT 1 FROM information_schema.tables
                    WHERE table_schema = 'public' AND table_name = '__EFMigrationsHistory'
                ) THEN
                    CREATE TABLE "__EFMigrationsHistory" (
                        "MigrationId" character varying(150) NOT NULL,
                        "ProductVersion" character varying(32) NOT NULL,
                        CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
                    );
                    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                    VALUES ('20261204203432_InitialPostgres', '10.0.0');
                END IF;
            END $$;
            """);

        context.Database.Migrate();
    }
    else
    {
        context.Database.EnsureCreated();
    }
    SeedData.Initialize(context);
    var mediaStorage = scope.ServiceProvider.GetService<IMediaStorageService>();
    await SeedData.UpgradeLegacySeedDataAsync(context, mediaStorage);
}

// Configure pipeline
app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();

// Enable Swagger UI for development and local testing (or when explicitly enabled)
if (app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "MySocialApp API V1");
        c.RoutePrefix = string.Empty; // Swagger at root
    });
}

app.UseCors("AllowAll");

var mediaOptions = builder.Configuration.GetSection(MediaStorageOptions.SectionName).Get<MediaStorageOptions>() ?? new MediaStorageOptions();
if (string.Equals(mediaOptions.Provider, "Local", StringComparison.OrdinalIgnoreCase))
{
    var storageRoot = MediaStorageOptions.ResolveRootPath(mediaOptions.RootPath, builder.Environment.ContentRootPath);
    if (!Directory.Exists(storageRoot))
    {
        Directory.CreateDirectory(storageRoot);
    }

    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(storageRoot),
        RequestPath = mediaOptions.BaseUrl.TrimEnd('/')
    });
}

app.UseAuthentication();
// Personalized API responses must never be shared by browsers or reverse proxies.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api") && context.User.Identity?.IsAuthenticated == true)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers.Vary = "Authorization, Origin";
            return Task.CompletedTask;
        });
    }
    await next();
});
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();

// SignalR Realtime Hub
app.MapHub<ChatHub>("/hubs/chat");

app.Run();

// Make Program class accessible for integration tests
public partial class Program { }
