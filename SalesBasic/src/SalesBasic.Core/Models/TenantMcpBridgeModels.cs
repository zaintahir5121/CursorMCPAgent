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
/// Final bridge answer: MCP tool data processed by the company's LLM when available;
/// otherwise the raw MCP tool result with an explicit reason the LLM was skipped.
/// </summary>
public sealed class TenantMcpBridgeReply
{
    public string CustomerKey { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public IReadOnlyList<string> ToolsUsed { get; set; } = [];
    public IReadOnlyList<TenantMcpToolResult> ToolResults { get; set; } = [];
    /// <summary>User-facing answer (LLM prose when UsedLlm; otherwise MCP tool result text).</summary>
    public string Answer { get; set; } = string.Empty;
    public bool UsedLlm { get; set; }
    /// <summary>True when MCP tools ran but company LLM was not used.</summary>
    public bool ReturnedMcpToolResultDirectly { get; set; }
    /// <summary>Exact reason LLM was skipped, e.g. not configured or call failed.</summary>
    public string? LlmSkipReason { get; set; }
    public bool Connected { get; set; }
    /// <summary>mcp-llm | mcp-tool-result | not-connected</summary>
    public string Mode { get; set; } = "mcp-bridge";
}
