namespace SalesBasic.Core.Models;

public sealed class SalesTeamAlert
{
    public string Kind { get; set; } = "chat";
    public string Title { get; set; } = "SalesBasic";
    public string Body { get; set; } = string.Empty;
    public string? SessionId { get; set; }
    public string? CustomerKey { get; set; }
    public string? CustomerName { get; set; }
}

public sealed class SalesHealthAdvice
{
    public bool ExistingCustomer { get; set; }
    public string Status { get; set; } = string.Empty;
    public string CustomerKey { get; set; } = string.Empty;
    public IReadOnlyList<string> Problems { get; set; } = [];
    public IReadOnlyList<string> HowWeHelp { get; set; } = [];
    public string Reply { get; set; } = string.Empty;
}
