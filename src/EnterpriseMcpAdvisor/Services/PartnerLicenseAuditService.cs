using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using EnterpriseMcpAdvisor.Models;

namespace EnterpriseMcpAdvisor.Services;

public sealed class PartnerLicenseAuditService
{
    private readonly ConcurrentDictionary<string, OAuthPkceSession> _sessions = new();
    private readonly List<DummyTenantDataset> _datasets;

    public PartnerLicenseAuditService()
    {
        _datasets = BuildDummyMalaysianPartnerDatasets();
    }

    public IReadOnlyList<PartnerCustomerTenant> ListTenants() =>
        _datasets.Select(d => d.Tenant).ToList();

    public OAuthPkceSession InitiateOAuthPkce(string tenantId, bool includeAnviMcp = true)
    {
        var dataset = ResolveDataset(tenantId);
        var sessionId = $"OAUTH-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var verifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))
            .Replace("+", "-").Replace("/", "_").TrimEnd('=');
        var challengeBytes = SHA256.HashData(Encoding.UTF8.GetBytes(verifier));
        var codeChallenge = Convert.ToBase64String(challengeBytes)
            .Replace("+", "-").Replace("/", "_").TrimEnd('=');

        var scopes = new List<string>
        {
            "openid",
            "profile",
            "planview.admin.users:read",
            "planview.admin.roles:read",
            "planview.product.usage:read"
        };

        if (includeAnviMcp && dataset.Tenant.AnviMcpEnabled)
        {
            scopes.Add("planview.anvi.mcp:read");
        }

        var session = new OAuthPkceSession
        {
            SessionId = sessionId,
            TenantId = dataset.Tenant.TenantId,
            CustomerName = dataset.Tenant.CustomerName,
            PlanviewDomain = dataset.Tenant.PlanviewDomain,
            CorporateSsoProvider = dataset.Tenant.CorporateSsoProvider,
            CustomerAdminEmail = dataset.Tenant.CustomerAdminEmail,
            AuthorizationEndpoint = $"https://id.planview.com/oauth2/authorize?tenant={dataset.Tenant.TenantId}&code_challenge_method=S256",
            PkceCodeChallenge = codeChallenge[..28] + "...",
            PkceMethod = "S256",
            State = Guid.NewGuid().ToString("N")[..12],
            RequestedReadOnlyScopes = scopes,
            Status = "AwaitingCustomerConsent",
            TokenTtlMinutes = 15,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        _sessions[sessionId] = session;
        return session;
    }

    public OAuthPkceSession ApproveOAuthAndIssueToken(string sessionId, bool includeAnviMcp = true)
    {
        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            throw new InvalidOperationException($"OAuth session '{sessionId}' was not found or has expired.");
        }

        var dataset = ResolveDataset(session.TenantId);
        if (!includeAnviMcp)
        {
            session.RequestedReadOnlyScopes.Remove("planview.anvi.mcp:read");
        }
        else if (dataset.Tenant.AnviMcpEnabled && !session.RequestedReadOnlyScopes.Contains("planview.anvi.mcp:read"))
        {
            session.RequestedReadOnlyScopes.Add("planview.anvi.mcp:read");
        }

        var tokenSuffix = Guid.NewGuid().ToString("N")[..10];
        session.Status = "TokenIssued";
        session.ScopedAccessTokenPreview = $"pv_ro_pkce_{dataset.Tenant.TenantId}_{tokenSuffix}•••";
        session.TokenExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(session.TokenTtlMinutes);
        return session;
    }

    public PartnerHealthCheckReport RunHealthCheck(string tenantId, bool includeAnviMcp = true, string? accessTokenPreview = null)
    {
        var dataset = ResolveDataset(tenantId);
        var tenant = dataset.Tenant;
        var tokenLabel = string.IsNullOrWhiteSpace(accessTokenPreview)
            ? $"pv_ro_pkce_{tenant.TenantId}_{Guid.NewGuid().ToString("N")[..8]}•••"
            : accessTokenPreview;

        var anviUsed = includeAnviMcp && tenant.AnviMcpEnabled;
        var anviSnapshot = anviUsed
            ? dataset.AnviMcpEnabledSnapshot
            : new AnviMcpUsageSnapshot
            {
                IncludedInRun = false,
                CustomerHasAnviEntitlement = tenant.AnviMcpEnabled,
                MaturityBand = tenant.AnviMcpEnabled
                    ? "Skipped by Partner Operator (Optional 3b disabled)"
                    : "Not Purchased — Anvi AI Units (AAU) Opportunity",
                StrategicVsBasicPercent = 0,
                PortfolioDepthSummary = tenant.AnviMcpEnabled
                    ? "Re-run with optional Anvi MCP scope enabled to inspect strategic vs. basic task usage."
                    : "Customer tenant does not hold Anvi AI Units; usage maturity inferred from REST API board & project metadata.",
                Observations = new List<string>
                {
                    tenant.AnviMcpEnabled
                        ? "Anvi MCP check was unchecked for this run; license audit relied on 3a Admin REST APIs + 3c Partner Billing."
                        : "Zero Anvi AI Units (AAUs) provisioned — strong candidate for a guided Anvi AI productivity pilot."
                }
            };

        var totalShelfwareWaste = dataset.ShelfwareModules.Sum(m => m.WastedAnnualSpendUsd);
        var totalOverLicensedSavings = dataset.OverLicensedUsers.Sum(u => u.EstimatedAnnualSavingsUsd);
        var totalRecoverableWaste = totalShelfwareWaste + totalOverLicensedSavings;
        var totalUpsell = dataset.UpsellSignals.Sum(s => s.EstimatedArrUpliftUsd);

        var trace = new List<PartnerAuditStepTrace>
        {
            new()
            {
                StepCode = "1",
                Title = "OAuth 2.0 + PKCE Redirect -> Planview ID",
                Detail = $"Customer Admin ({tenant.CustomerAdminEmail}) authenticated via {tenant.CorporateSsoProvider} on {tenant.PlanviewDomain} and approved read-only scopes.",
                DurationMs = 142
            },
            new()
            {
                StepCode = "2",
                Title = "Scoped Access Token Issued (Auto-Expires in 15m)",
                Detail = $"Short-lived read-only token ({tokenLabel}) passed to Partner Audit Agent (MCP Orchestrator). Zero long-lived credentials persisted.",
                DurationMs = 48
            },
            new()
            {
                StepCode = "3a",
                Title = "User & Role Metadata -> Planview Admin & Product REST APIs",
                Detail = $"Retrieved {dataset.AdminRestData.TotalProvisionedUsers} provisioned users ({dataset.AdminRestData.ActiveUsersLast90Days} active in 90d), role assignments & module records.",
                DurationMs = 285
            },
            new()
            {
                StepCode = "3b",
                Title = "Usage Maturity (Optional) -> Planview Anvi MCP Server",
                Detail = anviUsed
                    ? $"Evaluated strategic vs. basic usage ({anviSnapshot.StrategicVsBasicPercent}% strategic maturity) and portfolio depth via tenant-scoped Anvi MCP."
                    : anviSnapshot.MaturityBand,
                DurationMs = anviUsed ? 310 : 12
            },
            new()
            {
                StepCode = "3c",
                Title = "Purchased SKUs -> Partner CRM / Billing",
                Detail = $"Loaded {dataset.PartnerBillingData.PurchasedSkus.Count} contracted SKUs ({dataset.PartnerBillingData.TotalBoughtSeats} bought seats, ${tenant.AnnualContractValueUsd:N0} ACV, renewal {tenant.RenewalDate}).",
                DurationMs = 95
            },
            new()
            {
                StepCode = "4",
                Title = "Compare Bought vs. Used -> Optimization Report",
                Detail = $"Flagged {dataset.ShelfwareModules.Count} shelfware modules, {dataset.OverLicensedUsers.Count} over-licensed users (${totalRecoverableWaste:N0}/yr recoverable), and {dataset.UpsellSignals.Count} upsell signals (${totalUpsell:N0}/yr ARR).",
                DurationMs = 164
            }
        };

        var summary =
            $"{tenant.CustomerName} spends ${tenant.AnnualContractValueUsd:N0}/yr across {dataset.PartnerBillingData.TotalBoughtSeats} bought Planview seats " +
            $"(renewal in {tenant.DaysToRenewal} days). Comparing bought SKUs against 90-day tenant activity uncovered ${totalRecoverableWaste:N0}/yr in " +
            $"recoverable license waste ({dataset.ShelfwareModules.Count} underused shelfware modules + {dataset.OverLicensedUsers.Count} over-licensed users) " +
            $"and ${totalUpsell:N0}/yr in qualified upsell & tier-realignment opportunities.";

        return new PartnerHealthCheckReport
        {
            ReportId = $"RPT-{tenant.TenantId.ToUpperInvariant()}-{DateTimeOffset.UtcNow:HHmmss}",
            IsDemoDummyData = true,
            Tenant = tenant,
            AuthSummary = $"OAuth 2.0 + PKCE via Planview ID ({tenant.CorporateSsoProvider}) • Token {tokenLabel}",
            AdminRestData = dataset.AdminRestData,
            AnviMcpData = anviSnapshot,
            PartnerBillingData = dataset.PartnerBillingData,
            ShelfwareModules = dataset.ShelfwareModules,
            OverLicensedUsers = dataset.OverLicensedUsers,
            UpsellSignals = dataset.UpsellSignals,
            ExecutionTrace = trace,
            TotalRecoverableWasteUsd = totalRecoverableWaste,
            TotalUpsellOpportunityUsd = totalUpsell,
            OverallLicenseHealthScore = dataset.HealthScore,
            ExecutiveSummary = summary,
            GeneratedAtUtc = DateTimeOffset.UtcNow
        };
    }

    private DummyTenantDataset ResolveDataset(string tenantId)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
            return _datasets[0];

        return _datasets.FirstOrDefault(d =>
                   d.Tenant.TenantId.Equals(tenantId, StringComparison.OrdinalIgnoreCase) ||
                   d.Tenant.CustomerName.Contains(tenantId, StringComparison.OrdinalIgnoreCase))
               ?? _datasets[0];
    }

    private sealed class DummyTenantDataset
    {
        public PartnerCustomerTenant Tenant { get; set; } = new();
        public int HealthScore { get; set; }
        public AdminRestApiSnapshot AdminRestData { get; set; } = new();
        public AnviMcpUsageSnapshot AnviMcpEnabledSnapshot { get; set; } = new();
        public PartnerCrmBillingSnapshot PartnerBillingData { get; set; } = new();
        public List<ShelfwareModuleFinding> ShelfwareModules { get; set; } = new();
        public List<OverLicensedUserFinding> OverLicensedUsers { get; set; } = new();
        public List<UpsellSignalFinding> UpsellSignals { get; set; } = new();
    }

    private static List<DummyTenantDataset> BuildDummyMalaysianPartnerDatasets() => new()
    {
        // 1. Maybank Digital Transformation (Large Multi-Product Tenant with Shelfware + Over-Licensed + Upsell)
        new DummyTenantDataset
        {
            HealthScore = 64,
            Tenant = new PartnerCustomerTenant
            {
                TenantId = "my-fin-01",
                CustomerName = "Kuala Lumpur Digital Bank (Demo)",
                Industry = "Financial Services",
                Region = "Malaysia (Kuala Lumpur)",
                PlanviewDomain = "kldigitalbank.planview.com",
                CorporateSsoProvider = "Microsoft Entra ID",
                CustomerAdminName = "Aishah Rahman (VP Enterprise PMO)",
                CustomerAdminEmail = "aishah.rahman@kldigitalbank.demo.my",
                AnviMcpEnabled = true,
                RenewalDate = "2027-02-15",
                DaysToRenewal = 78,
                AnnualContractValueUsd = 318000m,
                SubscribedProducts = new() { "Planview Portfolios", "Planview AgilePlace", "Planview ProjectPlace", "Planview Viz", "Planview Hub" }
            },
            AdminRestData = new AdminRestApiSnapshot
            {
                TotalProvisionedUsers = 240,
                ActiveUsersLast90Days = 171,
                InactiveOrReadOnlyUsers = 69,
                AssignedRolesSummary = new()
                {
                    "95 Portfolios Full FLEX Users (28 only viewed executive dashboards)",
                    "80 AgilePlace Enterprise Users (68 active weekly)",
                    "45 ProjectPlace Full Users (only 7 logged in during last 90 days)",
                    "20 Planview Viz Value Stream Seats (only 3 active)"
                },
                ModuleRecordsSummary = new()
                {
                    "142 active strategic portfolios & CapEx budgets in Portfolios",
                    "38 AgilePlace boards integrated with Jira via Planview Hub",
                    "Only 2 active workspaces in ProjectPlace (legacy pilot)"
                }
            },
            AnviMcpEnabledSnapshot = new AnviMcpUsageSnapshot
            {
                IncludedInRun = true,
                CustomerHasAnviEntitlement = true,
                MaturityBand = "High Portfolio Depth • Uneven Module Adoption",
                StrategicVsBasicPercent = 76,
                PortfolioDepthSummary = "Strong strategic OKR & CapEx modeling in Portfolios; executive sponsors rely heavily on manual slide exports rather than Anvi insights.",
                Observations = new()
                {
                    "76% of Portfolios workspaces track full financials & resource capacity; 24% remain basic status trackers.",
                    "ProjectPlace workspaces show near-zero task collaboration (teams standardized on AgilePlace + Jira).",
                    "High executive demand for automated risk/dependency summaries — prime fit to expand Anvi AI Units (AAUs)."
                }
            },
            PartnerBillingData = new PartnerCrmBillingSnapshot
            {
                TotalBoughtSeats = 260,
                AnnualContractValueUsd = 318000m,
                RenewalDate = "2027-02-15",
                DaysToRenewal = 78,
                PurchasedSkus = new()
                {
                    new() { ProductName = "Planview Portfolios", LicenseTier = "Full FLEX User", BoughtSeats = 100, ActiveSeats90d = 72, AnnualSpendUsd = 148000m },
                    new() { ProductName = "Planview AgilePlace", LicenseTier = "Enterprise", BoughtSeats = 85, ActiveSeats90d = 68, AnnualSpendUsd = 58000m },
                    new() { ProductName = "Planview ProjectPlace", LicenseTier = "Full Collaboration", BoughtSeats = 50, ActiveSeats90d = 7, AnnualSpendUsd = 36000m },
                    new() { ProductName = "Planview Viz", LicenseTier = "Flow Analytics Pack", BoughtSeats = 25, ActiveSeats90d = 3, AnnualSpendUsd = 44000m },
                    new() { ProductName = "Planview Hub", LicenseTier = "Enterprise Connectors (4)", BoughtSeats = 4, ActiveSeats90d = 4, AnnualSpendUsd = 32000m }
                }
            },
            ShelfwareModules = new()
            {
                new()
                {
                    ProductName = "Planview ProjectPlace",
                    LicenseTier = "Full Collaboration (50 seats)",
                    BoughtSeats = 50,
                    ActiveSeats90d = 7,
                    UtilizationPercent = 14,
                    WastedAnnualSpendUsd = 30960m,
                    Recommendation = "Decommission redundant ProjectPlace seats at Feb renewal; migrate remaining 7 users onto existing AgilePlace boards."
                },
                new()
                {
                    ProductName = "Planview Viz",
                    LicenseTier = "Flow Analytics Pack (25 seats)",
                    BoughtSeats = 25,
                    ActiveSeats90d = 3,
                    UtilizationPercent = 12,
                    WastedAnnualSpendUsd = 38720m,
                    Recommendation = "Right-size Viz to starter executive pack or run a 30-day partner adoption workshop before renewal."
                }
            },
            OverLicensedUsers = new()
            {
                new() { UserName = "Farid Zainal (+ 11 PMO Stakeholders)", Department = "Retail Banking PMO", CurrentLicense = "Portfolios Full FLEX", Observed90DayActivity = "Read-only dashboard views (4 visits / 90d, 0 edits)", RecommendedLicense = "Portfolios View-Only / Contributor", EstimatedAnnualSavingsUsd = 11400m },
                new() { UserName = "Mei Ling Tan (+ 7 Finance Reviewers)", Department = "Group Finance", CurrentLicense = "Portfolios Full FLEX", Observed90DayActivity = "Monthly CapEx report export only (0 plan edits)", RecommendedLicense = "Portfolios Team / Viewer", EstimatedAnnualSavingsUsd = 7600m },
                new() { UserName = "Hafiz Iskandar (+ 5 Inactive Accounts)", Department = "Digital Channels", CurrentLicense = "AgilePlace Enterprise", Observed90DayActivity = "0 logins in 118+ days (staff rotated)", RecommendedLicense = "Reclaim & Reassign Seat", EstimatedAnnualSavingsUsd = 4100m }
            },
            UpsellSignals = new()
            {
                new()
                {
                    SignalTitle = "Expand Anvi AI Units (AAUs) for Executive Risk Briefings",
                    EvidenceSource = "3b. Planview Anvi MCP Server",
                    ObservedPattern = "PMO manually compiles 142 portfolio status packs bi-weekly; existing Anvi AAU pool hits 94% monthly utilization.",
                    RecommendedProduct = "Planview Anvi AI Enterprise AAU Expansion",
                    EstimatedArrUpliftUsd = 42000m,
                    Priority = "High"
                },
                new()
                {
                    SignalTitle = "Reinvest Shelfware Savings into AdaptiveWork PSA",
                    EvidenceSource = "3a. Admin REST APIs + 3c. Partner CRM",
                    ObservedPattern = "18 customer-facing IT consulting teams track billable milestones in Excel outside Portfolios.",
                    RecommendedProduct = "Planview AdaptiveWork (35 seats funded via reclaimed waste)",
                    EstimatedArrUpliftUsd = 48000m,
                    Priority = "Medium"
                }
            }
        },

        // 2. Axiata / Telecom Engineering (Classic "Wrong Product Fit" — using AgilePlace for Enterprise Portfolio!)
        new DummyTenantDataset
        {
            HealthScore = 58,
            Tenant = new PartnerCustomerTenant
            {
                TenantId = "my-telco-02",
                CustomerName = "Selangor Telecom Engineering (Demo)",
                Industry = "Telecommunications",
                Region = "Malaysia (Petaling Jaya)",
                PlanviewDomain = "selangortelco.planview.com",
                CorporateSsoProvider = "Okta Enterprise SSO",
                CustomerAdminName = "Daniel Lim (Head of Delivery Operations)",
                CustomerAdminEmail = "daniel.lim@selangortelco.demo.my",
                AnviMcpEnabled = false,
                RenewalDate = "2027-04-01",
                DaysToRenewal = 123,
                AnnualContractValueUsd = 114000m,
                SubscribedProducts = new() { "Planview AgilePlace", "Planview ProjectPlace" }
            },
            AdminRestData = new AdminRestApiSnapshot
            {
                TotalProvisionedUsers = 145,
                ActiveUsersLast90Days = 112,
                InactiveOrReadOnlyUsers = 33,
                AssignedRolesSummary = new()
                {
                    "105 AgilePlace Enterprise Users (96 active; 42 custom 'Budget/CapEx' Kanban boards)",
                    "40 ProjectPlace Full Users (only 16 active in last 90 days)"
                },
                ModuleRecordsSummary = new()
                {
                    "42 AgilePlace boards manually tracking multi-year CapEx & resource allocation in custom card fields",
                    "No automated Jira / Azure DevOps connector — 6 engineers manually copy status every Friday",
                    "19 unused ProjectPlace team spaces created over 180 days ago"
                }
            },
            AnviMcpEnabledSnapshot = new AnviMcpUsageSnapshot
            {
                IncludedInRun = false,
                CustomerHasAnviEntitlement = false,
                MaturityBand = "Not Purchased — High Upsell Fit",
                StrategicVsBasicPercent = 0,
                PortfolioDepthSummary = "Customer has not enabled Anvi AI Units yet."
            },
            PartnerBillingData = new PartnerCrmBillingSnapshot
            {
                TotalBoughtSeats = 155,
                AnnualContractValueUsd = 114000m,
                RenewalDate = "2027-04-01",
                DaysToRenewal = 123,
                PurchasedSkus = new()
                {
                    new() { ProductName = "Planview AgilePlace", LicenseTier = "Enterprise", BoughtSeats = 110, ActiveSeats90d = 96, AnnualSpendUsd = 76000m },
                    new() { ProductName = "Planview ProjectPlace", LicenseTier = "Full Collaboration", BoughtSeats = 45, ActiveSeats90d = 16, AnnualSpendUsd = 38000m }
                }
            },
            ShelfwareModules = new()
            {
                new()
                {
                    ProductName = "Planview ProjectPlace",
                    LicenseTier = "Full Collaboration (45 seats)",
                    BoughtSeats = 45,
                    ActiveSeats90d = 16,
                    UtilizationPercent = 36,
                    WastedAnnualSpendUsd = 24480m,
                    Recommendation = "Trim 25 unused ProjectPlace seats and reallocate budget toward a Tier 2/3 portfolio upgrade."
                }
            },
            OverLicensedUsers = new()
            {
                new() { UserName = "Nurul Huda (+ 8 Regional Managers)", Department = "Network Rollout", CurrentLicense = "AgilePlace Enterprise", Observed90DayActivity = "View-only board checks (0 card updates in 90d)", RecommendedLicense = "Viewer / Read-Only License", EstimatedAnnualSavingsUsd = 5400m },
                new() { UserName = "Rajesh Kumar (+ 6 Former Contractors)", Department = "5G Core Engineering", CurrentLicense = "ProjectPlace Full", Observed90DayActivity = "0 logins in 105+ days", RecommendedLicense = "Reclaim Seat Immediately", EstimatedAnnualSavingsUsd = 4900m }
            },
            UpsellSignals = new()
            {
                new()
                {
                    SignalTitle = "Wrong Product Fit: Upgrade Makeshift Kanban Roadmaps -> Planview Portfolios",
                    EvidenceSource = "3a. Planview Admin & Product REST APIs",
                    ObservedPattern = "42 AgilePlace boards use manual text fields for CapEx budgets, resource capacity & executive roadmaps — classic outgrowing-Tier-1 signal.",
                    RecommendedProduct = "Planview Portfolios (Tier 3 Enterprise Upgrade)",
                    EstimatedArrUpliftUsd = 95000m,
                    Priority = "Critical"
                },
                new()
                {
                    SignalTitle = "Eliminate Manual Friday Syncs with Planview Hub",
                    EvidenceSource = "3a. Admin REST APIs",
                    ObservedPattern = "140+ weekly card updates reference Jira & Azure DevOps ticket IDs pasted manually.",
                    RecommendedProduct = "Planview Hub (Jira + Azure DevOps Sync)",
                    EstimatedArrUpliftUsd = 26000m,
                    Priority = "High"
                },
                new()
                {
                    SignalTitle = "Introduce Anvi AI Starter Pack for Executive Rollups",
                    EvidenceSource = "3b. Anvi Entitlement Gap",
                    ObservedPattern = "Zero AI Units currently licensed; leadership spends 12 hrs/week consolidating delivery status.",
                    RecommendedProduct = "Planview Anvi AI Starter AAUs",
                    EstimatedArrUpliftUsd = 18000m,
                    Priority = "Medium"
                }
            }
        },

        // 3. Penang Energy & Industrial PMO (Healthy Core, High Over-Licensing + Cross-Department AdaptiveWork Upsell)
        new DummyTenantDataset
        {
            HealthScore = 74,
            Tenant = new PartnerCustomerTenant
            {
                TenantId = "my-energy-03",
                CustomerName = "Penang Energy & Industrial PMO (Demo)",
                Industry = "Energy & Manufacturing",
                Region = "Malaysia (Penang)",
                PlanviewDomain = "penangenergy.planview.com",
                CorporateSsoProvider = "Microsoft Entra ID",
                CustomerAdminName = "Siti Nurhaliza Aziz (Director, Strategic PMO)",
                CustomerAdminEmail = "siti.aziz@penangenergy.demo.my",
                AnviMcpEnabled = true,
                RenewalDate = "2027-01-31",
                DaysToRenewal = 63,
                AnnualContractValueUsd = 245000m,
                SubscribedProducts = new() { "Planview Portfolios", "Planview AdaptiveWork", "Planview Hub" }
            },
            AdminRestData = new AdminRestApiSnapshot
            {
                TotalProvisionedUsers = 190,
                ActiveUsersLast90Days = 148,
                InactiveOrReadOnlyUsers = 42,
                AssignedRolesSummary = new()
                {
                    "80 Portfolios Full FLEX Users (61 active weekly, 19 read-only)",
                    "90 AdaptiveWork Full Users (72 active, 18 idle 90+ days)",
                    "20 AdaptiveWork Time-Only Contributors (15 active)"
                },
                ModuleRecordsSummary = new()
                {
                    "96 capital engineering projects with full planned-vs-actual financials",
                    "SAP ERP + Microsoft Teams connectors active via Planview Hub"
                }
            },
            AnviMcpEnabledSnapshot = new AnviMcpUsageSnapshot
            {
                IncludedInRun = true,
                CustomerHasAnviEntitlement = true,
                MaturityBand = "High Strategic Adoption • Ready for Agile Scaling",
                StrategicVsBasicPercent = 84,
                PortfolioDepthSummary = "84% of projects maintain live resource forecasts & milestone health; 5 plant-automation teams are requesting Kanban delivery boards.",
                Observations = new()
                {
                    "84% strategic portfolio maturity — highest tier of executive financial tracking.",
                    "AdaptiveWork teams show strong time-entry compliance (91%) but 18 dormant full licenses remain assigned.",
                    "5 OT/Software automation squads are tracking sprints in spreadsheets — immediate AgilePlace expansion."
                }
            },
            PartnerBillingData = new PartnerCrmBillingSnapshot
            {
                TotalBoughtSeats = 205,
                AnnualContractValueUsd = 245000m,
                RenewalDate = "2027-01-31",
                DaysToRenewal = 63,
                PurchasedSkus = new()
                {
                    new() { ProductName = "Planview Portfolios", LicenseTier = "Full FLEX User", BoughtSeats = 85, ActiveSeats90d = 61, AnnualSpendUsd = 128000m },
                    new() { ProductName = "Planview AdaptiveWork", LicenseTier = "Enterprise Full", BoughtSeats = 100, ActiveSeats90d = 72, AnnualSpendUsd = 89000m },
                    new() { ProductName = "Planview Hub", LicenseTier = "ERP + DevOps Pack", BoughtSeats = 20, ActiveSeats90d = 15, AnnualSpendUsd = 28000m }
                }
            },
            ShelfwareModules = new()
            {
                new()
                {
                    ProductName = "AdaptiveWork Unassigned Buffer Pool",
                    LicenseTier = "Enterprise Full (28 idle/unassigned seats)",
                    BoughtSeats = 100,
                    ActiveSeats90d = 72,
                    UtilizationPercent = 72,
                    WastedAnnualSpendUsd = 24920m,
                    Recommendation = "True-down 20 idle AdaptiveWork seats at Jan 31 renewal and apply savings to AgilePlace for plant IT squads."
                }
            },
            OverLicensedUsers = new()
            {
                new() { UserName = "Chong Wei Ming (+ 12 Plant Directors)", Department = "Operations Leadership", CurrentLicense = "Portfolios Full FLEX", Observed90DayActivity = "Executive dashboard review only (0 edits)", RecommendedLicense = "Portfolios Executive Viewer", EstimatedAnnualSavingsUsd = 12350m },
                new() { UserName = "Azman Yusof (+ 6 Contractors)", Department = "Turnaround Engineering", CurrentLicense = "AdaptiveWork Full", Observed90DayActivity = "Timesheet submission only (0 project admin)", RecommendedLicense = "AdaptiveWork Time-Only Seat", EstimatedAnnualSavingsUsd = 3900m }
            },
            UpsellSignals = new()
            {
                new()
                {
                    SignalTitle = "Add Planview AgilePlace for 5 Plant-Automation Squads",
                    EvidenceSource = "3b. Planview Anvi MCP Server",
                    ObservedPattern = "Software & OT squads track sprint work outside AdaptiveWork, causing visibility gaps in Portfolios.",
                    RecommendedProduct = "Planview AgilePlace (50 seats) + Hub Sync",
                    EstimatedArrUpliftUsd = 36000m,
                    Priority = "High"
                }
            }
        }
    };
}
