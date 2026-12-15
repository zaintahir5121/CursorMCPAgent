namespace SalesBasic.Core.Models;

/// <summary>
/// Result of one Salesforce/Planview MCP tool invocation used by the chat bridge.
/// </summary>
public sealed class TenantMcpToolResult
{
    public string ToolName { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string CustomerKey { get; set; } = string.Empty;
    public bool Ok { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    public string? Error { get; set; }
}

/// <summary>
/// Final bridge answer: MCP tool data processed by the company's LLM (or deterministic fallback).
/// </summary>
public sealed class TenantMcpBridgeReply
{
    public string CustomerKey { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public IReadOnlyList<string> ToolsUsed { get; set; } = [];
    public IReadOnlyList<TenantMcpToolResult> ToolResults { get; set; } = [];
    /// <summary>User-facing answer after LLM (or local) synthesis of MCP payloads.</summary>
    public string Answer { get; set; } = string.Empty;
    public bool UsedLlm { get; set; }
    public bool Connected { get; set; }
    public string Mode { get; set; } = "mcp-bridge";
}
