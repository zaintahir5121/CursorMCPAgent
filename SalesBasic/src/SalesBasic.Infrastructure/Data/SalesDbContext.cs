using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;

namespace SalesBasic.Infrastructure.Data;

public sealed class AppUserEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "Seller";
    public string? EntraObjectId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ChatSessionEntity
{
    public string SessionId { get; set; } = string.Empty;
    public string Payload { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class BuyerMemoryEntity
{
    public string MemoryKey { get; set; } = string.Empty;
    public string Payload { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TenantConnectionEntity
{
    public string ConnectionId { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string CustomerKey { get; set; } = string.Empty;
    public string Payload { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SalesActivityEntity
{
    public long Id { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string? SessionId { get; set; }
    public string? CustomerKey { get; set; }
    public bool TeamsDelivered { get; set; }
    public string? TeamsError { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Metadata for a document pushed to Azure AI Search. The chunks themselves are not stored here.</summary>
public sealed class KnowledgeDocumentEntity
{
    public string Id { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Vendor { get; set; } = "handbook";
    public int ChunkCount { get; set; }
    public string IndexMode { get; set; } = "azure-search";
    public string? SearchIndex { get; set; }
    public DateTimeOffset IndexedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SalesDbContext(DbContextOptions<SalesDbContext> options) : DbContext(options)
{
    public DbSet<AppUserEntity> Users => Set<AppUserEntity>();
    public DbSet<ChatSessionEntity> ChatSessions => Set<ChatSessionEntity>();
    public DbSet<BuyerMemoryEntity> BuyerMemories => Set<BuyerMemoryEntity>();
    public DbSet<TenantConnectionEntity> TenantConnections => Set<TenantConnectionEntity>();
    public DbSet<SalesActivityEntity> Activities => Set<SalesActivityEntity>();
    public DbSet<KnowledgeDocumentEntity> KnowledgeDocuments => Set<KnowledgeDocumentEntity>();
    public DbSet<SurveyDefinitionEntity> SurveyDefinitions => Set<SurveyDefinitionEntity>();
    public DbSet<SurveyResponseEntity> SurveyResponses => Set<SurveyResponseEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUserEntity>(e =>
        {
            e.ToTable("AppUsers");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(320);
            e.Property(x => x.DisplayName).HasMaxLength(200);
            e.Property(x => x.Role).HasMaxLength(40);
            e.Property(x => x.EntraObjectId).HasMaxLength(80);
        });

        modelBuilder.Entity<ChatSessionEntity>(e =>
        {
            e.ToTable("ChatSessions");
            e.HasKey(x => x.SessionId);
            e.Property(x => x.SessionId).HasMaxLength(64);
            e.Property(x => x.Payload).HasColumnType("nvarchar(max)");
        });

        modelBuilder.Entity<BuyerMemoryEntity>(e =>
        {
            e.ToTable("BuyerMemories");
            e.HasKey(x => x.MemoryKey);
            e.Property(x => x.MemoryKey).HasMaxLength(360);
            e.Property(x => x.Payload).HasColumnType("nvarchar(max)");
        });

        modelBuilder.Entity<TenantConnectionEntity>(e =>
        {
            e.ToTable("TenantConnections");
            e.HasKey(x => x.ConnectionId);
            e.Property(x => x.ConnectionId).HasMaxLength(64);
            e.Property(x => x.Provider).HasMaxLength(40);
            e.Property(x => x.CustomerKey).HasMaxLength(200);
            e.Property(x => x.Payload).HasColumnType("nvarchar(max)");
            e.HasIndex(x => new { x.Provider, x.CustomerKey });
        });

        modelBuilder.Entity<SalesActivityEntity>(e =>
        {
            e.ToTable("SalesActivities");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Kind).HasMaxLength(40);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Body).HasColumnType("nvarchar(max)");
            e.Property(x => x.SessionId).HasMaxLength(64);
            e.Property(x => x.CustomerKey).HasMaxLength(200);
            e.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<KnowledgeDocumentEntity>(e =>
        {
            e.ToTable("KnowledgeDocuments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.FileName).HasMaxLength(260);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Vendor).HasMaxLength(80);
            e.Property(x => x.IndexMode).HasMaxLength(40);
            e.Property(x => x.SearchIndex).HasMaxLength(120);
        });

        modelBuilder.Entity<SurveyDefinitionEntity>(e =>
        {
            e.ToTable("SurveyDefinitions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Audience).HasMaxLength(40);
            e.Property(x => x.Intro).HasMaxLength(1000);
            e.Property(x => x.QuestionsJson).HasColumnType("nvarchar(max)");
        });

        modelBuilder.Entity<SurveyResponseEntity>(e =>
        {
            e.ToTable("SurveyResponses");
            e.HasKey(x => x.SessionId);
            e.Property(x => x.SessionId).HasMaxLength(64);
            e.Property(x => x.SurveyId).HasMaxLength(64);
            e.Property(x => x.Company).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(320);
            e.Property(x => x.AnswersJson).HasColumnType("nvarchar(max)");
        });
    }
}

public static class SalesJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
}

public static class SalesUserSeeder
{
    public static async Task SeedAsync(SalesDbContext db, string? email, string? password, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var normalized = email.Trim().ToLowerInvariant();
        var existing = await db.Users.FirstOrDefaultAsync(u => u.Email == normalized, ct);
        if (existing is not null)
        {
            if (string.IsNullOrWhiteSpace(existing.PasswordHash))
            {
                existing.PasswordHash = PasswordHasher.Hash(password);
                await db.SaveChangesAsync(ct);
            }

            return;
        }

        db.Users.Add(new AppUserEntity
        {
            Email = normalized,
            DisplayName = "SalesBasic seller",
            PasswordHash = PasswordHasher.Hash(password),
            Role = "Admin"
        });
        await db.SaveChangesAsync(ct);
    }
}
