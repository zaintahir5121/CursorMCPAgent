using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Options;
using SalesBasic.Core.Sales;

namespace SalesBasic.Infrastructure.Data;

public sealed record SalesPrincipal(string Email, string DisplayName, string Role);

public interface ISalesSignIn
{
    Task<SalesPrincipal?> ValidateLocalAsync(string email, string password, CancellationToken ct = default);
    Task RememberEntraUserAsync(string email, string displayName, string? objectId, CancellationToken ct = default);
}

public sealed class SalesSignInService(IServiceScopeFactory scopes, IOptions<SalesBasicOptions> options) : ISalesSignIn
{
    public async Task<SalesPrincipal?> ValidateLocalAsync(string email, string password, CancellationToken ct = default)
    {
        var normalized = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalized) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        if (options.Value.UseSqlServer)
        {
            using var hold = DbHold.Open(scopes);
            var user = await hold.Db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == normalized, ct);
            if (user is not null && PasswordHasher.Verify(password, user.PasswordHash))
            {
                return new SalesPrincipal(user.Email, user.DisplayName, user.Role);
            }

            if (MatchesDevLogin(normalized, password))
            {
                return new SalesPrincipal(normalized, "Sales Basic demo", "Admin");
            }

            return null;
        }

        if (MatchesDevLogin(normalized, password))
        {
            return new SalesPrincipal(normalized, "Sales Basic demo", "Admin");
        }

        return null;
    }

    private bool MatchesDevLogin(string normalized, string password)
    {
        var dev = options.Value;
        return dev.AllowDevLogin
               && string.Equals(normalized, dev.DevAdminEmail.Trim(), StringComparison.OrdinalIgnoreCase)
               && !string.IsNullOrEmpty(dev.DevAdminPassword)
               && password == dev.DevAdminPassword;
    }

    public async Task RememberEntraUserAsync(string email, string displayName, string? objectId, CancellationToken ct = default)
    {
        if (!options.Value.UseSqlServer || string.IsNullOrWhiteSpace(email))
        {
            return;
        }

        var normalized = email.Trim().ToLowerInvariant();
        using var hold = DbHold.Open(scopes);
        var db = hold.Db;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalized, ct);
        if (user is null)
        {
            db.Users.Add(new AppUserEntity
            {
                Email = normalized,
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? normalized : displayName,
                Role = "Seller",
                EntraObjectId = objectId,
                PasswordHash = string.Empty
            });
        }
        else
        {
            user.DisplayName = string.IsNullOrWhiteSpace(displayName) ? user.DisplayName : displayName;
            user.EntraObjectId = objectId ?? user.EntraObjectId;
        }

        await db.SaveChangesAsync(ct);
    }

}

public static class SalesSqlProbe
{
    public static bool TryOpen(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        try
        {
            using var connection = new SqlConnection(connectionString);
            connection.Open();
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Creates the database named in the connection string when SQL Server is up and that database is missing.</summary>
    public static void EnsureDatabase(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString);
            var database = builder.InitialCatalog?.Trim();
            if (string.IsNullOrWhiteSpace(database) || !IsSafeDatabaseName(database))
            {
                return;
            }

            builder.InitialCatalog = "master";
            using var connection = new SqlConnection(builder.ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                IF DB_ID(@name) IS NULL
                BEGIN
                    DECLARE @sql nvarchar(400) = N'CREATE DATABASE ' + QUOTENAME(@name);
                    EXEC (@sql);
                END
                """;
            command.Parameters.Add(new SqlParameter("@name", database));
            command.ExecuteNonQuery();
        }
        catch
        {
            // The probe below reports the server as unreachable and the app stays on file storage.
        }
    }

    private static bool IsSafeDatabaseName(string name) =>
        name.Length <= 128 && name.All(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-');
}

public static class SalesDatabaseBootstrap
{
    public static async Task ApplyAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetService<SalesDbContext>();
        if (db is null)
        {
            return;
        }

        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("""
            IF OBJECT_ID(N'dbo.BuyerMemories', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.BuyerMemories
                (
                    MemoryKey nvarchar(360) NOT NULL CONSTRAINT PK_BuyerMemories PRIMARY KEY,
                    Payload nvarchar(max) NOT NULL,
                    UpdatedAt datetimeoffset NOT NULL
                );
            END
            """);
        var options = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<SalesBasicOptions>>().Value;
        if (options.AllowDevLogin)
        {
            await SalesUserSeeder.SeedAsync(db, options.DevAdminEmail, options.DevAdminPassword, ct);
            var previous = await db.Users.FirstOrDefaultAsync(u => u.Email == "seller@localhost", ct);
            if (previous is not null
                && !string.Equals(options.DevAdminEmail.Trim(), "seller@localhost", StringComparison.OrdinalIgnoreCase))
            {
                db.Users.Remove(previous);
                await db.SaveChangesAsync(ct);
            }
        }
    }
}
