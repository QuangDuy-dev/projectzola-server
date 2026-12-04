using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MySocialApp.Infrastructure.Data;

/// <summary>
/// Ensures `dotnet ef migrations add` always targets PostgreSQL (Neon) without requiring a live DB connection.
/// </summary>
public class PostgresDesignTimeDbContextFactory : IDesignTimeDbContextFactory<MySocialAppDbContext>
{
    public MySocialAppDbContext CreateDbContext(string[] args)
    {
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? Environment.GetEnvironmentVariable("DATABASE_URL")
            ?? "Host=localhost;Port=5432;Database=mysocialapp_design;Username=postgres;Password=postgres";

        var optionsBuilder = new DbContextOptionsBuilder<MySocialAppDbContext>();
        optionsBuilder.UseNpgsql(connectionString);

        return new MySocialAppDbContext(optionsBuilder.Options);
    }
}
