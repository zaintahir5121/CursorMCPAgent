namespace Advisor.Core.Models;

public enum ProductDomain
{
    Planview,
    Salesforce
}

public sealed class LicenseRole
{
    public string Name { get; set; } = string.Empty;
    public string WhenToUse { get; set; } = string.Empty;
    public string? PricingUnit { get; set; }
}

public sealed class ProductRecord
{
    public string Id { get; set; } = string.Empty;
    public ProductDomain Domain { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public List<string> BestFor { get; set; } = [];
    public List<string> NotIdealFor { get; set; } = [];
    public string LicensingModel { get; set; } = "sales_quoted";
    public List<LicenseRole> RolesOrTiers { get; set; } = [];
    public List<string> AddOns { get; set; } = [];
    public List<string> Tips { get; set; } = [];
    public List<string> Keywords { get; set; } = [];
    public List<string> SourceUrls { get; set; } = [];
    public DateTimeOffset LastVerified { get; set; } = DateTimeOffset.UtcNow;
    public bool IsActive { get; set; } = true;
    public int Priority { get; set; } = 100;
}

public sealed class KnowledgeChunk
{
    public string ChunkId { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public ProductDomain Domain { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public float[]? Embedding { get; set; }
}

public sealed class RetrievalHit
{
    public KnowledgeChunk Chunk { get; set; } = new();
    public ProductRecord? Product { get; set; }
    public double Score { get; set; }
}

public sealed class ChatRequest
{
    public string Message { get; set; } = string.Empty;
    public string? SessionId { get; set; }
    public string? DomainPreference { get; set; } // auto | planview | salesforce
    /// <summary>customer (external) or internal (SE/sales). Customer channel never runs write tools.</summary>
    public string? Channel { get; set; }
}

public sealed class RoleGuidance
{
    public string Name { get; set; } = string.Empty;
    public string WhenToUse { get; set; } = string.Empty;
    public int? EstimatedCount { get; set; }
}

public sealed class LicenseGuidance
{
    public string Model { get; set; } = "sales_quoted";
    public string Recommendation { get; set; } = string.Empty;
    public List<RoleGuidance> RolesOrTiers { get; set; } = [];
}

public sealed class PrimaryRecommendation
{
    public string ProductName { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string Why { get; set; } = string.Empty;
    public LicenseGuidance LicenseGuidance { get; set; } = new();
}

public sealed class AddonRecommendation
{
    public string ProductName { get; set; } = string.Empty;
    public string Why { get; set; } = string.Empty;
}

public sealed class Citation
{
    public string Title { get; set; } = string.Empty;
    public string? Url { get; set; }
}

public sealed class SalesHandoff
{
    public bool Enabled { get; set; } = true;
    public string ContactName { get; set; } = "AGONE Sales Desk";
    public string Phone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string MailtoUrl { get; set; } = string.Empty;
    public string TelUrl { get; set; } = string.Empty;
}

/// <summary>
/// Discriminated advisor response. type = recommendation | clarification
/// </summary>
public sealed class AdvisorResponse
{
    public string Type { get; set; } = "recommendation"; // recommendation | clarification
    public string? Domain { get; set; }
    public string Confidence { get; set; } = "medium";
    public string Summary { get; set; } = string.Empty;
    public PrimaryRecommendation? Primary { get; set; }
    public List<AddonRecommendation> Addons { get; set; } = [];
    public List<string> Tips { get; set; } = [];
    public List<Citation> Citations { get; set; } = [];
    public List<string> ClarifyingQuestions { get; set; } = [];
    public SalesHandoff SalesHandoff { get; set; } = new();
    public string Disclaimer { get; set; } = "Recommendations are advisory. Commercial terms are confirmed by Sales.";
    public DiscoveryAssessment? Discovery { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Channel { get; set; } = "customer";
    public string Engine { get; set; } = "deterministic";
    public string RetrievalBackend { get; set; } = "local-hybrid";
    public List<RetrievalHitDto> Retrieved { get; set; } = [];
    public List<string> AgentActions { get; set; } = [];
}

public sealed class RetrievalHitDto
{
    public string ProductId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public double Score { get; set; }
    public string Snippet { get; set; } = string.Empty;
}

public sealed class KnowledgeCatalogDocument
{
    public string Domain { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<ProductRecord> Products { get; set; } = [];
}

public sealed class KnowledgeStats
{
    public int PlanviewProducts { get; set; }
    public int SalesforceProducts { get; set; }
    public int TotalChunks { get; set; }
    public DateTimeOffset LoadedAt { get; set; }
    public string KnowledgeRoot { get; set; } = string.Empty;
}
