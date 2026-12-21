namespace SalesBasic.Core.Models;

/// <summary>Durable facts about one buyer, kept across chat sessions.</summary>
public sealed class BuyerMemory
{
    public string MemoryKey { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? FullName { get; set; }
    public string? Company { get; set; }
    public string? Role { get; set; }
    public string? PainPoint { get; set; }
    public string? Timeline { get; set; }
    public string? Interest { get; set; }
    public int? EmployeeCount { get; set; }
    public string? LastObjection { get; set; }
    public string? LastSessionId { get; set; }
    public string Summary { get; set; } = string.Empty;
    public List<string> Facts { get; set; } = [];
    public List<string> Questions { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
