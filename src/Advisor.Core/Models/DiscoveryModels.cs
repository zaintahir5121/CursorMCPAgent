namespace Advisor.Core.Models;

public sealed class PlanviewDiscoveryRules
{
    public string Domain { get; set; } = "planview";
    public string Version { get; set; } = "2026-12-08";
    public List<string> SourceGuides { get; set; } = [];
    public List<string> Principles { get; set; } = [];
    public List<DiscoverySignalRule> SignalRules { get; set; } = [];
    public List<DiscoveryCapabilityRule> Capabilities { get; set; } = [];
    public List<DiscoveryServiceRule> Services { get; set; } = [];
    public Dictionary<string, List<string>> FollowUps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<DiscoveryFrameworkNote> Frameworks { get; set; } = [];
    public List<string> Personas { get; set; } = [];
    public List<string> Industries { get; set; } = [];
    public string ShortcutPhrase { get; set; } = string.Empty;
}

public sealed class DiscoverySignalRule
{
    public string Id { get; set; } = string.Empty;
    public string Hypothesis { get; set; } = string.Empty;
    public string PrimaryQuestion { get; set; } = string.Empty;
    public string Guidance { get; set; } = string.Empty;
    public List<string> Phrases { get; set; } = [];
}

public sealed class DiscoveryCapabilityRule
{
    public string Id { get; set; } = string.Empty;
    public string Problem { get; set; } = string.Empty;
    public string Capability { get; set; } = string.Empty;
    public List<string> Products { get; set; } = [];
    public List<string> Phrases { get; set; } = [];
}

public sealed class DiscoveryServiceRule
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string When { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public List<string> Phrases { get; set; } = [];
}

public sealed class DiscoveryFrameworkNote
{
    public string Name { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// First-pass Planview discovery hypothesis. Not a product score.
/// </summary>
public sealed class DiscoveryAssessment
{
    public string Hypothesis { get; set; } = "NeedMoreEvidence";
    public string ProblemRestatement { get; set; } = string.Empty;
    public List<string> TriggerPhrases { get; set; } = [];
    public List<string> Capabilities { get; set; } = [];
    public List<string> ProductsToValidate { get; set; } = [];
    public string ServiceName { get; set; } = string.Empty;
    public string ServiceWhy { get; set; } = string.Empty;
    public List<string> OpenQuestions { get; set; } = [];
    public string HandoffIntent { get; set; } = "discovery_session";
    public string? Note { get; set; }
}
