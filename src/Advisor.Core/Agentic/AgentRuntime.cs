using Advisor.Core.Options;
using Microsoft.Extensions.Options;

namespace Advisor.Core.Agentic;

public sealed record AgentToolDescriptor(string Name, string Description, bool IsWrite, bool Enabled);

public interface IAgentRuntime
{
    IReadOnlyList<AgentToolDescriptor> ListTools(string channel);
    Task<string> InvokeAsync(string toolName, string input, string channel, CancellationToken ct = default);
}

/// <summary>
/// Extension point for the agentic phase. Read tools can be enabled now.
/// Write tools (CRM create, entitlement change) stay blocked until AllowWriteTools is true
/// and the caller is not on the customer channel.
/// </summary>
public sealed class AgentRuntime : IAgentRuntime
{
    private readonly AgenticOptions _options;

    public AgentRuntime(IOptions<AdvisorOptions> options)
    {
        _options = options.Value.Agentic;
    }

    public IReadOnlyList<AgentToolDescriptor> ListTools(string channel)
    {
        var customer = IsCustomer(channel);
        var writes = _options.Enabled && _options.AllowWriteTools && !customer;
        var reads = _options.Enabled;
        return
        [
            new("planview_lookup_entitlement", "Read Planview entitlement / seat mix (API phase).", false, reads),
            new("salesforce_lookup_org", "Read Salesforce org edition and installed packages.", false, reads),
            new("salesforce_draft_opportunity", "Draft a Salesforce Opportunity. Requires human approval.", true, writes),
            new("planview_draft_quote_packet", "Draft a Planview commercial packet for sales. Does not submit.", true, writes)
        ];
    }

    public Task<string> InvokeAsync(string toolName, string input, string channel, CancellationToken ct = default)
    {
        var tool = ListTools(channel).FirstOrDefault(t => t.Name.Equals(toolName, StringComparison.OrdinalIgnoreCase));
        if (tool is null) return Task.FromResult($"Unknown tool '{toolName}'.");
        if (!tool.Enabled)
        {
            return Task.FromResult(tool.IsWrite
                ? "Write tools are disabled. Enable AGONEAdvisor:Agentic:AllowWriteTools and use the internal channel."
                : "Agentic read tools are disabled. Set AGONEAdvisor:Agentic:Enabled=true and configure product APIs.");
        }

        return Task.FromResult(
            $"Tool '{tool.Name}' is registered for the agentic phase. Connector is not configured yet. Input captured: {Truncate(input, 240)}");
    }

    private static bool IsCustomer(string channel)
        => string.IsNullOrWhiteSpace(channel) || channel.Equals("customer", StringComparison.OrdinalIgnoreCase);

    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value[..max];
}
