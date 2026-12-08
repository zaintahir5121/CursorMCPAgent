# Bill of Materials (BOM)  
## Product Advisor Agent — Dev / QA / Prod

**Principle:** Microsoft-first MVP. Same topology in all environments; scale and HA differ by env.

Currency: USD indicative list/capacity sizing for planning only — replace with Enterprise Agreement rates during commercial review.

---

## 1. BOM Summary Matrix

| # | Component | SKU / Service | Dev | QA | Prod | Notes |
|---|-----------|---------------|-----|----|------|-------|
| 1 | Azure Subscription | Enterprise / MCA | Shared or dedicated | Dedicated | Dedicated | Prefer separate subscriptions for Prod |
| 2 | Entra ID | Tenant + App Registrations | 1 app | 1 app | 1 app (+ prod SPA) | Managed Identity for resources |
| 3 | Azure AI Foundry Hub | AI Hub | 1 | 1 | 1 | Or 1 hub multi-project if policy allows |
| 4 | Azure AI Foundry Project | AI Project | 1 | 1 | 1 | Hosts agents |
| 5 | Azure OpenAI / Foundry Models | GPT-4.1/4o + mini | S0 | S0 | PTU or S0+quota | Mini for router; large for advisors |
| 6 | Azure AI Agent Service | Foundry Agents | 3 agents | 3 | 3 | Router, Planview, Salesforce |
| 7 | Azure AI Search | Basic / Standard | Basic | Basic | Standard S1+ | 2 indexes (+ optional vector config) |
| 8 | Azure AI Content Safety | Standard | Yes | Yes | Yes | Input/output filter |
| 9 | Storage Account | General-purpose v2 | 1 | 1 | 1 (ZRS) | Docs, scrape landing, chat artifacts |
| 10 | Key Vault | Standard | 1 | 1 | 1 | Secrets, connection strings |
| 11 | App Service / Container Apps | B1 / D1 → P1v3 | B1 | S1 | P1v3 (×2) | API + UI |
| 12 | Azure Functions / ACA Jobs | Consumption | Yes | Yes | Yes | Ingestion & scrape |
| 13 | Application Insights + Log Analytics | Pay-as-you-go | Yes | Yes | Yes | Tracing, eval metrics |
| 14 | Azure Cache for Redis (optional MVP+) | Basic C0 | — | C0 | C1 | Session / FAQ cache |
| 15 | API Management (optional) | Developer / Standard | — | Dev | Standard | Externalize API later |
| 16 | Front Door / WAF (Prod) | Standard | — | — | Yes | Public chat edge |
| 17 | Private Endpoints | Search, OpenAI, KV, Storage | — | Optional | Required | Prod hardening |
| 18 | GitHub / Azure DevOps | Pipelines | Yes | Yes | Yes | Build, eval, deploy |
| 19 | Microsoft 365 mailbox / Teams | Sales CTA | Shared | Shared | Prod sales DL | mailto / Teams link |
| 20 | Domain name + TLS | App Service managed cert | — | qa. | prod. | |

---

## 2. Environment Sizing Guidance

### 2.1 Dev

| Resource | Suggested size | Rationale |
|----------|----------------|-----------|
| App Service | B1 (Linux) | Low cost iteration |
| AI Search | Basic (1 replica) | Small indexes OK |
| OpenAI | Pay-go, shared quota | Prompt experiments |
| Functions | Consumption | Scrape trials |
| Agents | 3 (dev names) | Isolated prompts |
| Data | Synthetic + subset of KB | No full scrape dumps with PII |

**Monthly ballpark (list, light use):** ~$400–900  

### 2.2 QA

| Resource | Suggested size | Rationale |
|----------|----------------|-----------|
| App Service | S1 | UAT concurrency |
| AI Search | Basic or S1 | Near-prod retrieval |
| OpenAI | Separate deployment names | Stable eval baselines |
| Content Safety | On | Policy testing |
| Functions | Consumption / EP1 | Full ingestion dry-run |
| Observability | Full | Capture eval runs |

**Monthly ballpark:** ~$900–1,800  

### 2.3 Prod (Pilot → GA)

| Resource | Pilot | GA |
|----------|-------|-----|
| App Service / ACA | P1v3 × 1–2 | P1v3/P2v3 × 2+ zone redundant |
| AI Search | S1 | S1/S2, replicas ≥ 2 |
| OpenAI | S0 reserved quota | Consider PTU for stable latency |
| Front Door + WAF | Yes | Yes |
| Private Link | Yes | Yes |
| Redis | Optional | Recommended |
| Backup / soft delete | On | On |
| DR | Same-region ZRS | Paired region strategy (Phase 2) |

**Monthly ballpark (pilot):** ~$2,500–6,000 depending on tokens  
**GA:** driven mainly by model tokens + Search SKU  

---

## 3. Software BOM (.NET MVP)

| Component | Choice | License |
|-----------|--------|---------|
| Runtime | .NET 8 LTS | Free |
| Web | ASP.NET Core + Blazor Server (or minimal API + static HTML) | Free |
| Orchestration | Semantic Kernel + Agents Orchestration | Open source |
| Azure SDKs | Azure.Identity, AI.Projects, Search, Storage, OpenAI | Open source |
| Validation | System.Text.Json + JSON Schema | Free |
| Tests | xUnit + eval harness | Free |
| IaC | Bicep or Terraform (AzureRM) | Free |
| CI/CD | GitHub Actions | Per GitHub plan |

No non-Microsoft LLM required for MVP.

---

## 4. Knowledge / Data BOM

| Item | Dev | QA | Prod |
|------|-----|----|------|
| Planview curated pack | Sample subset | Full Director pack | Versioned releases |
| Salesforce catalog | 100–500 listings | Full approved scrape | Scheduled refresh |
| Embeddings model | text-embedding-3-large (or Foundry equiv.) | Same | Same |
| Index: `idx-planview-products` | Yes | Yes | Yes |
| Index: `idx-salesforce-catalog` | Yes | Yes | Yes |
| Index: `idx-internal-sales` (optional) | — | Yes | Yes (RBAC restricted) |

---

## 5. People / Services BOM (non-cloud)

| Role | Dev | QA | Prod pilot |
|------|-----|----|------------|
| Solution Architect | 0.25 FTE | 0.15 | 0.1 |
| .NET Engineer | 1.0 | 0.5 | 0.3 |
| Data / ML engineer | 0.5 | 0.5 | 0.25 |
| Planview SME (Director) | 0.1 | 0.2 UAT | 0.05 |
| Salesforce SME | 0.1 | 0.2 UAT | 0.05 |
| Sales ops | — | 0.1 | 0.2 (lead handling) |
| Security review | — | 1 review | Continuous |

---

## 6. Cost Control Levers

1. Use **small model** for Domain Router; large model only for specialist advisors.  
2. Cache identical FAQ embeddings / answers in Redis.  
3. Cap `max_tokens` and retrieval `top_k` (e.g., 6–8 chunks).  
4. Scrape incremental diffs, not full rebuild daily.  
5. Separate OpenAI deployments so Dev experiments cannot starve Prod quota.  

---

## 7. Procurement Checklist (Microsoft MVP)

- [ ] Azure subscription(s) with AI Foundry + OpenAI quota in target region  
- [ ] Entra app registrations + consent  
- [ ] Foundry Hub / Project created  
- [ ] Model deployments approved (GPT + embeddings)  
- [ ] AI Search service provisioned  
- [ ] Key Vault + Managed Identities wired  
- [ ] Sales distribution list / phone for CTA  
- [ ] Legal sign-off for Salesforce web scrape scope  
- [ ] Planview knowledge pack transfer (confidentiality agreement if needed)  

---

## 8. Region Recommendation

Pick **one primary region** with Azure OpenAI + AI Foundry availability (e.g., East US 2 / Sweden Central / West Europe — confirm current quota). Keep Dev/QA/Prod in the **same region** for MVP to reduce latency and private-link complexity; add paired-region DR after pilot.
