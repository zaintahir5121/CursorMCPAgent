using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Core.Sales;

namespace SalesBasic.Infrastructure.Data;

public sealed class SurveyDefinitionEntity
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string Intro { get; set; } = string.Empty;
    public string QuestionsJson { get; set; } = "[]";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SurveyResponseEntity
{
    public string SessionId { get; set; } = string.Empty;
    public string SurveyId { get; set; } = CustomerSurvey.Salesforce;
    public string? Company { get; set; }
    public string? Email { get; set; }
    public string AnswersJson { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Survey definitions and answers. SQL Server when it is connected, otherwise JSON files next to the session store.
/// </summary>
public sealed class SurveyStore(IServiceScopeFactory scopes, IOptions<SalesBasicOptions> options) : ISurveyStore
{
    private readonly bool _sql = options.Value.UseSqlServer;
    private readonly string _root = ResolveRoot(options.Value);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _ensured;

    public async Task<SurveyDefinition> GetAsync(string surveyId, CancellationToken ct = default)
    {
        var id = CustomerSurvey.Known(surveyId) ? surveyId.Trim().ToLowerInvariant() : CustomerSurvey.Salesforce;
        if (_sql)
        {
            using var hold = DbHold.Open(scopes);
            await EnsureSqlAsync(hold.Db, ct);
            var row = await hold.Db.Set<SurveyDefinitionEntity>().AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == id, ct);
            if (row is null)
            {
                var created = CustomerSurvey.Default(id);
                await SaveDefinitionAsync(created, ct);
                return created;
            }

            return await KeepCurrentAsync(FromRow(row), ct);
        }

        await _gate.WaitAsync(ct);
        try
        {
            var path = DefinitionPath(id);
            if (!File.Exists(path))
            {
                var created = CustomerSurvey.Default(id);
                Directory.CreateDirectory(_root);
                await File.WriteAllTextAsync(path, SalesJson.Serialize(created), ct);
                return created;
            }

            var stored = SalesJson.Deserialize<SurveyDefinition>(await File.ReadAllTextAsync(path, ct)) ?? CustomerSurvey.Default(id);
            if (!CustomerSurvey.UsesRetiredDefaults(stored))
            {
                return stored;
            }

            var current = CustomerSurvey.Default(id);
            await File.WriteAllTextAsync(path, SalesJson.Serialize(current), ct);
            return current;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveDefinitionAsync(SurveyDefinition definition, CancellationToken ct = default)
    {
        var id = CustomerSurvey.Known(definition.Id) ? definition.Id.Trim().ToLowerInvariant() : CustomerSurvey.Salesforce;
        definition.Id = id;
        definition.Audience = id;
        definition.UpdatedAt = DateTimeOffset.UtcNow;
        definition.Questions ??= [];
        if (_sql)
        {
            using var hold = DbHold.Open(scopes);
            await EnsureSqlAsync(hold.Db, ct);
            var set = hold.Db.Set<SurveyDefinitionEntity>();
            var row = await set.FirstOrDefaultAsync(s => s.Id == definition.Id, ct);
            if (row is null)
            {
                set.Add(ToRow(definition));
            }
            else
            {
                row.Title = definition.Title;
                row.Intro = definition.Intro;
                row.Audience = definition.Audience;
                row.QuestionsJson = SalesJson.Serialize(definition.Questions);
                row.UpdatedAt = definition.UpdatedAt;
            }

            await hold.Db.SaveChangesAsync(ct);
            return;
        }

        await _gate.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(_root);
            await File.WriteAllTextAsync(DefinitionPath(definition.Id), SalesJson.Serialize(definition), ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<SurveyResponseRecord> GetResponseAsync(string sessionId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return new SurveyResponseRecord();
        }

        if (_sql)
        {
            using var hold = DbHold.Open(scopes);
            await EnsureSqlAsync(hold.Db, ct);
            var row = await hold.Db.Set<SurveyResponseEntity>().AsNoTracking()
                .FirstOrDefaultAsync(s => s.SessionId == sessionId, ct);
            return row is null
                ? new SurveyResponseRecord { SessionId = sessionId }
                : FromRow(row);
        }

        var path = ResponsePath(sessionId);
        if (!File.Exists(path))
        {
            return new SurveyResponseRecord { SessionId = sessionId };
        }

        return SalesJson.Deserialize<SurveyResponseRecord>(await File.ReadAllTextAsync(path, ct))
               ?? new SurveyResponseRecord { SessionId = sessionId };
    }

    public async Task SaveResponseAsync(SurveyResponseRecord response, CancellationToken ct = default)
    {
        response.UpdatedAt = DateTimeOffset.UtcNow;
        response.Sheets ??= new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        if (_sql)
        {
            using var hold = DbHold.Open(scopes);
            await EnsureSqlAsync(hold.Db, ct);
            var set = hold.Db.Set<SurveyResponseEntity>();
            var row = await set.FirstOrDefaultAsync(s => s.SessionId == response.SessionId, ct);
            if (row is null)
            {
                set.Add(ToRow(response));
            }
            else
            {
                row.Company = response.Company;
                row.Email = response.Email;
                row.AnswersJson = SalesJson.Serialize(response.Sheets);
                row.UpdatedAt = response.UpdatedAt;
            }

            await hold.Db.SaveChangesAsync(ct);
            return;
        }

        Directory.CreateDirectory(Path.Combine(_root, "responses"));
        await File.WriteAllTextAsync(ResponsePath(response.SessionId), SalesJson.Serialize(response), ct);
    }

    private async Task EnsureSqlAsync(SalesDbContext db, CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _ensured, 1) == 1)
        {
            return;
        }

        const string sql = """
            IF OBJECT_ID(N'dbo.SurveyDefinitions', N'U') IS NULL
            CREATE TABLE dbo.SurveyDefinitions (
                Id nvarchar(64) NOT NULL CONSTRAINT PK_SurveyDefinitions PRIMARY KEY,
                Title nvarchar(200) NOT NULL,
                Audience nvarchar(40) NOT NULL,
                Intro nvarchar(1000) NOT NULL,
                QuestionsJson nvarchar(max) NOT NULL,
                UpdatedAt datetimeoffset NOT NULL
            );
            IF OBJECT_ID(N'dbo.SurveyResponses', N'U') IS NULL
            CREATE TABLE dbo.SurveyResponses (
                SessionId nvarchar(64) NOT NULL CONSTRAINT PK_SurveyResponses PRIMARY KEY,
                SurveyId nvarchar(64) NOT NULL,
                Company nvarchar(200) NULL,
                Email nvarchar(320) NULL,
                AnswersJson nvarchar(max) NOT NULL,
                UpdatedAt datetimeoffset NOT NULL
            );
            """;
        await db.Database.ExecuteSqlRawAsync(sql, ct);
    }

    private async Task<SurveyDefinition> KeepCurrentAsync(SurveyDefinition stored, CancellationToken ct)
    {
        if (!CustomerSurvey.UsesRetiredDefaults(stored))
        {
            return stored;
        }

        var current = CustomerSurvey.Default(stored.Id);
        await SaveDefinitionAsync(current, ct);
        return current;
    }

    private string DefinitionPath(string surveyId) => Path.Combine(_root, surveyId + ".json");
    private string ResponsePath(string sessionId) => Path.Combine(_root, "responses", sessionId + ".json");

    private static string ResolveRoot(SalesBasicOptions o)
    {
        if (!string.IsNullOrWhiteSpace(o.SurveysPath))
        {
            return Path.GetFullPath(o.SurveysPath);
        }

        var sessions = Path.GetFullPath(string.IsNullOrWhiteSpace(o.SessionStorePath) ? "App_Data/sessions" : o.SessionStorePath);
        var parent = Path.GetDirectoryName(sessions);
        return Path.Combine(parent ?? sessions, "surveys");
    }

    private static SurveyDefinition FromRow(SurveyDefinitionEntity row) => new()
    {
        Id = row.Id,
        Title = row.Title,
        Audience = row.Audience,
        Intro = row.Intro,
        UpdatedAt = row.UpdatedAt,
        Questions = SalesJson.Deserialize<List<SurveyQuestion>>(row.QuestionsJson) ?? []
    };

    private static SurveyDefinitionEntity ToRow(SurveyDefinition definition) => new()
    {
        Id = definition.Id,
        Title = definition.Title,
        Audience = definition.Audience,
        Intro = definition.Intro,
        QuestionsJson = SalesJson.Serialize(definition.Questions),
        UpdatedAt = definition.UpdatedAt
    };

    private static SurveyResponseRecord FromRow(SurveyResponseEntity row) => new()
    {
        SessionId = row.SessionId,
        SurveyId = row.SurveyId,
        Company = row.Company,
        Email = row.Email,
        UpdatedAt = row.UpdatedAt,
        Sheets = ReadSheets(row.AnswersJson)
    };

    private static SurveyResponseEntity ToRow(SurveyResponseRecord response) => new()
    {
        SessionId = response.SessionId,
        SurveyId = response.SurveyId,
        Company = response.Company,
        Email = response.Email,
        AnswersJson = SalesJson.Serialize(response.Sheets),
        UpdatedAt = response.UpdatedAt
    };

    private static Dictionary<string, Dictionary<string, string>> ReadSheets(string json)
    {
        try
        {
            var sheets = SalesJson.Deserialize<Dictionary<string, Dictionary<string, string>>>(json);
            if (sheets is not null && sheets.Count > 0 && sheets.Values.All(v => v is not null))
            {
                return new Dictionary<string, Dictionary<string, string>>(sheets, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // Older rows stored one flat answer map.
        }

        var flat = SalesJson.Deserialize<Dictionary<string, string>>(json);
        if (flat is null || flat.Count == 0)
        {
            return new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        }

        return new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            [CustomerSurvey.Salesforce] = new Dictionary<string, string>(flat, StringComparer.OrdinalIgnoreCase)
        };
    }
}
