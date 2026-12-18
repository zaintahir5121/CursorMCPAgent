namespace SalesBasic.Core.Models;

public sealed class IndexedDocumentChunk
{
    public string Id { get; set; } = string.Empty;
    public string DocumentId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Vendor { get; set; } = "handbook";
    public string Content { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public int ChunkIndex { get; set; }
    public float[]? Embedding { get; set; }
}

public sealed class DocumentIngestResult
{
    public string DocumentId { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public int ChunkCount { get; set; }
    public string IndexMode { get; set; } = "local"; // local | azure-search
    public string Message { get; set; } = string.Empty;
}

public sealed class RagAnswer
{
    public string Answer { get; set; } = string.Empty;
    public IReadOnlyList<KnowledgeHit> Citations { get; set; } = [];
    public bool UsedLlm { get; set; }
    public string Mode { get; set; } = "keyword"; // keyword | hybrid-rag
}

public sealed class SalesforceCustomerContext
{
    public bool Found { get; set; }
    public string? AccountId { get; set; }
    public string? AccountName { get; set; }
    public string? AccountType { get; set; }
    public string? Industry { get; set; }
    public string? OwnerName { get; set; }
    public string? ContactId { get; set; }
    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public int OpenOpportunityCount { get; set; }
    public decimal OpenPipelineAmount { get; set; }
    public IReadOnlyList<string> RecentOpportunityNames { get; set; } = [];
    public IReadOnlyList<string> ClosedLostNames { get; set; } = [];
    public bool IsExistingCustomer { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string Source { get; set; } = "none"; // none | file-sample | salesforce-api
}
