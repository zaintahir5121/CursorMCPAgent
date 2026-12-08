namespace Advisor.Core.Options;

public sealed class AdvisorOptions
{
    public const string SectionName = "AGONEAdvisor";

    public string AppName { get; set; } = "AGONEAdvisor";
    public string KnowledgeRoot { get; set; } = "data/knowledge";
    public string AdminApiKey { get; set; } = "change-me-admin-key";
    public SalesContactOptions Sales { get; set; } = new();
    public AzureOpenAiOptions AzureOpenAI { get; set; } = new();
    public AzureAiSearchOptions AzureAiSearch { get; set; } = new();
    public AgenticOptions Agentic { get; set; } = new();
    public RagOptions Rag { get; set; } = new();
}

public sealed class SalesContactOptions
{
    public string PlanviewEmail { get; set; } = "planview.sales@example.com";
    public string PlanviewPhone { get; set; } = "+1-555-0100";
    public string PlanviewContactName { get; set; } = "Planview Sales Desk";
    public string SalesforceEmail { get; set; } = "salesforce.sales@example.com";
    public string SalesforcePhone { get; set; } = "+1-555-0101";
    public string SalesforceContactName { get; set; } = "Salesforce Sales Desk";
}

public sealed class AzureOpenAiOptions
{
    /// <summary>When false or endpoint/key missing, local hybrid RAG + deterministic advisor is used.</summary>
    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string ChatDeployment { get; set; } = "gpt-4o";
    public string EmbeddingDeployment { get; set; } = "text-embedding-3-large";
}

public sealed class AzureAiSearchOptions
{
    /// <summary>When true and endpoint/key/index are set, hybrid RAG queries Azure AI Search first.</summary>
    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string IndexName { get; set; } = "agone-advisor-kb";
    public int VectorDimensions { get; set; } = 3072;
}

public sealed class AgenticOptions
{
    /// <summary>Phase 2: allow read tools. Write tools stay off until explicitly enabled.</summary>
    public bool Enabled { get; set; }
    public bool AllowWriteTools { get; set; }
}

public sealed class RagOptions
{
    public int TopK { get; set; } = 6;
    public double MinScore { get; set; } = 0.08;
    public bool UseEmbeddingsWhenAvailable { get; set; } = true;
    public int MaxChunkChars { get; set; } = 900;
}
