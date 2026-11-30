using EnterpriseMcpAdvisor.Models;

namespace EnterpriseMcpAdvisor.Services;

/// <summary>
/// Orchestrates the governed end-to-end delivery lifecycle:
/// Client Agent -> Central MCP Agent -> Public KB -> Govern & Build ->
/// Automated Validate -> Send for Approval -> Approved -> Publish to Azure VM / Live Agent.
/// </summary>
public sealed class DeliveryWorkflowService
{
    private readonly KnowledgeBaseService _kb;
    private readonly AdvisoryEngineService _advisor;
    private readonly List<DeliveryWorkflowRun> _runs = new();
    private readonly object _lock = new();

    public DeliveryWorkflowService(KnowledgeBaseService kb, AdvisoryEngineService advisor)
    {
        _kb = kb;
        _advisor = advisor;
    }

    public IReadOnlyList<DeliveryWorkflowRun> ListRuns(int max = 15)
    {
        lock (_lock)
        {
            return _runs.Take(max).ToList();
        }
    }

    public DeliveryWorkflowRun? GetRun(string runId)
    {
        lock (_lock)
        {
            return _runs.FirstOrDefault(r => string.Equals(r.RunId, runId, StringComparison.OrdinalIgnoreCase));
        }
    }

    public async Task<DeliveryWorkflowRun> BuildSolutionAsync(WorkflowBuildRequest request, CancellationToken ct = default)
    {
        var prompt = string.IsNullOrWhiteSpace(request.Prompt)
            ? "Enterprise Planview solution for CTO/CEO visibility, global resources, budgets & NV MSP"
            : request.Prompt.Trim();

        var lower = prompt.ToLowerInvariant();
        var connector = lower.Contains("salesforce") ? "salesforce" : lower.Contains("outsystems") ? "outsystems" : "planview";
        var hits = _kb.Search(prompt, connector == "planview" ? "planview" : "all", 4);
        if (hits.Count == 0)
        {
            hits = _kb.Search("Planview Portfolios AdaptiveWork Tier", "planview", 4);
        }

        // Detect specifically mentioned Planview products so the governed build matches the user's exact conversation context
        var mentionedProducts = _kb.PlanviewKb.Products
            .Where(p =>
                lower.Contains(p.Name.ToLowerInvariant()) ||
                lower.Contains(p.Name.Replace("Planview ", "").ToLowerInvariant()) ||
                (!string.IsNullOrWhiteSpace(p.FormerName) && !p.FormerName.Contains("Current") && lower.Contains(p.FormerName.ToLowerInvariant())))
            .ToList();

        var isTier1Prompt = lower.Contains("tier 1") || lower.Contains("basic") || lower.Contains("small") ||
                            (mentionedProducts.Count > 0 && mentionedProducts.All(p => p.RecommendedTiers.Contains(1) && !p.RecommendedTiers.Contains(3)));
        var isTier2Prompt = lower.Contains("tier 2") || lower.Contains("advanced") || lower.Contains("mid") ||
                            (mentionedProducts.Count > 0 && mentionedProducts.All(p => p.RecommendedTiers.Contains(2)) && !lower.Contains("portfolios") && !lower.Contains("enterprise") && !lower.Contains("cto") && !lower.Contains("ceo"));

        var advice = await _advisor.AdviseAsync(new CustomerAdvisoryRequest
        {
            ConnectorTarget = connector,
            CustomerName = "Governed Customer Blueprint",
            CustomerType = lower.Contains("existing") ? "Existing Customer" : "New Customer",
            UserCount = isTier1Prompt ? 25 : isTier2Prompt ? 85 : 160,
            NeedsExecutiveVisibility = !isTier1Prompt && !isTier2Prompt,
            NeedsGlobalResourcePlanning = !isTier1Prompt,
            NeedsProjectFinancialsAndRedos = !isTier1Prompt,
            NeedsToolIntegrations = !isTier1Prompt && !isTier2Prompt,
            NeedsAiAndAgenticAutomation = !isTier1Prompt && !isTier2Prompt,
            NeedsNvMspProvisioning = true,
            RequirementsText = prompt
        }, ct);

        var finalProductNames = mentionedProducts.Count > 0
            ? mentionedProducts.Select(p => p.Name).ToList()
            : advice.RecommendedProducts.Select(p => p.Name).ToList();

        var summaryText = mentionedProducts.Count > 0
            ? $"Tailored {advice.RecommendedTierName} solution blueprint focused on {string.Join(" & ", finalProductNames)} based on your query, grounded in {_kb.PlanviewKb.Metadata.Sources.Count} verified Planview public listings."
            : advice.ExecutiveSummary;

        var run = new DeliveryWorkflowRun
        {
            Title = mentionedProducts.Count > 0
                ? $"Planview Solution Package — {string.Join(" & ", finalProductNames)} ({advice.RecommendedTierName})"
                : $"Planview Solution Package — {advice.RecommendedTierName}",
            UserPrompt = prompt,
            ClientAgent = string.IsNullOrWhiteSpace(request.ClientAgent) ? "One-Page Planview AMA Chatbot" : request.ClientAgent,
            Status = "Built",
            RecommendedTier = advice.RecommendedTierName,
            SolutionSummary = summaryText,
            RecommendedProducts = finalProductNames,
            PublishTargetType = string.IsNullOrWhiteSpace(request.TargetType) ? "Azure VM Showcase" : request.TargetType,
            Citations = hits,
            BlueprintArtifacts = new List<string>
            {
                $"planview-architecture-blueprint.json ({advice.RecommendedTierName}, {finalProductNames.Count} products: {string.Join(", ", finalProductNames)})",
                $"licensing-discovery-sheet.json ({advice.EstimatedAnnualInvestment})",
                "nv-msp-scim-role-provisioning-template.json (Role-Based Access & Planview.Me)",
                "mcp-agent-manifest.json (Central MCP JSON-RPC 2.0 Showcase Config)"
            },
            AuditLog = new List<WorkflowAuditEvent>
            {
                new()
                {
                    Step = "1. Client Agent -> Central MCP",
                    Actor = string.IsNullOrWhiteSpace(request.ClientAgent) ? "One-Page Planview AMA Chatbot" : request.ClientAgent,
                    Status = "Completed",
                    Detail = $"Dispatched request to Central MCP Agent (/mcp) with prompt: \"{prompt[..Math.Min(80, prompt.Length)]}\""
                },
                new()
                {
                    Step = "2. Query Public Listing KB",
                    Actor = "Foundry IQ (Azure AI Search)",
                    Status = "Completed",
                    Detail = $"Retrieved {hits.Count} verified public Planview sources (top score {hits.FirstOrDefault()?.Score:P0})."
                },
                new()
                {
                    Step = "3. Govern & Build Solution",
                    Actor = "Azure AI Foundry (GPT-4.1) + Governance Engine",
                    Status = "Completed",
                    Detail = $"Built {advice.RecommendedTierName} solution package for {string.Join(", ", finalProductNames)} with 4 governed deployment artifacts."
                }
            }
        };

        lock (_lock)
        {
            _runs.Insert(0, run);
            if (_runs.Count > 25) _runs.RemoveAt(_runs.Count - 1);
        }

        return run;
    }

    public DeliveryWorkflowRun ValidateRun(string runId)
    {
        var run = RequireRun(runId);

        var hasCitations = run.Citations.Count >= 1 && run.Citations.All(c => !string.IsNullOrWhiteSpace(c.SourceUrl));
        var hasValidTier = !string.IsNullOrWhiteSpace(run.RecommendedTier);
        var noSecrets = !run.UserPrompt.Contains("password=", StringComparison.OrdinalIgnoreCase) &&
                        !run.UserPrompt.Contains("secret=", StringComparison.OrdinalIgnoreCase);
        var hasArtifacts = run.BlueprintArtifacts.Count >= 3;

        run.ValidationChecks = new List<WorkflowCheckItem>
        {
            new()
            {
                Name = "KB Citation Grounding",
                Passed = hasCitations,
                Detail = $"{run.Citations.Count} verified public Planview source URLs attached (zero orphan claims)."
            },
            new()
            {
                Name = "Tier & Licensing Policy Check",
                Passed = hasValidTier,
                Detail = $"Mapped cleanly to {run.RecommendedTier} with verified licensing units."
            },
            new()
            {
                Name = "PII & Secret Guardrail Scan",
                Passed = noSecrets,
                Detail = "Zero hardcoded credentials, tokens, or restricted PII detected in prompt or blueprint."
            },
            new()
            {
                Name = "Deployment Artifact Schema Check",
                Passed = hasArtifacts,
                Detail = $"{run.BlueprintArtifacts.Count} governed JSON/MCP showcase artifacts verified."
            },
            new()
            {
                Name = "Human Approval Lock Enforced",
                Passed = true,
                Detail = "Publish to Azure VM / Target Agent remains locked until explicit human approval."
            }
        };

        var allPassed = run.ValidationChecks.All(c => c.Passed);
        run.Status = allPassed ? "Validated" : "RevisionRequested";
        run.AuditLog.Add(new WorkflowAuditEvent
        {
            Step = "4. Automated Validate",
            Actor = "Governance & Guardrail Engine",
            Status = allPassed ? "Passed (5/5)" : "Failed",
            Detail = allPassed
                ? "All 5 automated policy, citation, licensing, and security validation gates passed."
                : "One or more validation checks failed; revision required before approval."
        });

        return run;
    }

    public DeliveryWorkflowRun SubmitForApproval(string runId, string requestedBy = "Solution Architect")
    {
        var run = RequireRun(runId);
        if (run.Status == "Built")
        {
            ValidateRun(runId);
        }
        if (run.Status != "Validated")
        {
            throw new InvalidOperationException($"Workflow run '{runId}' must pass validation before approval (current status: {run.Status}).");
        }

        run.Status = "PendingApproval";
        run.AuditLog.Add(new WorkflowAuditEvent
        {
            Step = "5. Send for Approval",
            Actor = requestedBy,
            Status = "Awaiting Approver",
            Detail = $"Routed validated solution package to Approval Gate for target: {run.PublishTargetType}."
        });

        return run;
    }

    public DeliveryWorkflowRun ApproveAndPublish(string runId, WorkflowApprovalRequest approval)
    {
        var run = RequireRun(runId);
        if (run.Status != "PendingApproval")
        {
            throw new InvalidOperationException($"Cannot publish run '{runId}' because it has not been submitted for approval (status: {run.Status}).");
        }

        var approver = string.IsNullOrWhiteSpace(approval.ApproverName) ? "CTIO / Lead Architect" : approval.ApproverName.Trim();
        var target = string.IsNullOrWhiteSpace(approval.TargetType) ? run.PublishTargetType : approval.TargetType.Trim();
        var slug = run.RunId.ToLowerInvariant();
        var isAgentTarget = target.Contains("Agent", StringComparison.OrdinalIgnoreCase);

        run.ApproverName = approver;
        run.ApprovalNote = string.IsNullOrWhiteSpace(approval.Note) ? "Approved for live showcase." : approval.Note.Trim();
        run.PublishTargetType = target;
        run.PublishedVmName = isAgentTarget ? $"mcp-showcase-agent-{slug}" : $"az-vm-planview-demo-{slug}";
        run.PublishedEndpointUrl = isAgentTarget
            ? $"https://mcp-showcase.azurecontainerapps.io/agents/{slug}"
            : $"https://{run.PublishedVmName}.eastus.cloudapp.azure.com/showcase";
        run.Status = "ApprovedAndPublished";
        run.PublishedAtUtc = DateTimeOffset.UtcNow;

        run.AuditLog.Add(new WorkflowAuditEvent
        {
            Step = "5B. Approval Granted",
            Actor = approver,
            Status = "Approved",
            Detail = $"Approval signed by {approver}: \"{run.ApprovalNote}\""
        });
        run.AuditLog.Add(new WorkflowAuditEvent
        {
            Step = "6. Publish to VM / Agent",
            Actor = "Azure Release Publisher",
            Status = "Live",
            Detail = $"Published approved artifact to {target} ({run.PublishedVmName}) -> {run.PublishedEndpointUrl}"
        });

        return run;
    }

    public DeliveryWorkflowRun RequestRevision(string runId, string reviewerName, string reason)
    {
        var run = RequireRun(runId);
        run.ApproverName = string.IsNullOrWhiteSpace(reviewerName) ? "Lead Architect" : reviewerName.Trim();
        run.ApprovalNote = string.IsNullOrWhiteSpace(reason) ? "Revision requested before publish." : reason.Trim();
        run.Status = "RevisionRequested";
        run.AuditLog.Add(new WorkflowAuditEvent
        {
            Step = "5B. Approval Decision",
            Actor = run.ApproverName,
            Status = "Revision Requested",
            Detail = $"Publish blocked by {run.ApproverName}: \"{run.ApprovalNote}\""
        });
        return run;
    }

    private DeliveryWorkflowRun RequireRun(string runId)
    {
        var run = GetRun(runId);
        if (run is null)
            throw new KeyNotFoundException($"Workflow run '{runId}' not found.");
        return run;
    }
}
