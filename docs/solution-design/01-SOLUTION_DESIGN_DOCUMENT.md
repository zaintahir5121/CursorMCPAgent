# Solution Design Document  
## AGONEAdvisor — Planview & Salesforce Advisory Agent

| Field | Value |
|-------|--------|
| Document ID | SDD-ADV-001 |
| Version | 2.0 |
| Status | Implementation baseline |
| Product | AGONEAdvisor |
| Platform | Microsoft Azure AI Foundry + .NET 8 + Azure AI Search + MCP |
| Hosting | IIS OutOfProcess (MVP) → Azure App Service / Container Apps |

---

## 1. Executive Summary

AGONEAdvisor is a **single, short-answer advisory chatbot**. The customer describes a need. The agent:

1. Locks **Planview** or **Salesforce** context (chip → session → keywords).
2. Retrieves only that domain’s knowledge from **one Azure AI Search index** filtered by `domain`.
3. Returns a **compact recommendation card** (product or first-pass Planview hypothesis, one tip or service, sources, sales / Aventra handoff).
4. Exposes the same tools over **MCP** at `/mcp` for other clients.

**MVP = advise + hand off.**  
**Phase 2 = agentic** (Planview tenant health check via OAuth 2.0 + PKCE, CRM writes with approval).

Chat answers stay **to the point**. No long reports. No invented list prices.

---

## 2. Business Problem

| Stakeholder | Need |
|-------------|------|
| Customer | Fast product / fit advice, then a human |
| Aventra / Planview sellers | Discovery hypothesis, one service, qualified handoff |
| Salesforce sellers | Edition / cloud fit from curated catalog |
| Architecture | Microsoft Foundry pattern that grows into audit + publish agents |

---

## 3. Solution Concept

> Tell us what you need. AGONEAdvisor picks Planview or Salesforce, answers briefly, cites sources, and connects you to sales.

| Mode | Behaviour |
|------|-----------|
| Planview | First-pass hypothesis from Aventra discovery guides (AdaptiveWork, Portfolios, both, or need more evidence) + one Aventra service |
| Salesforce | Primary product / edition from catalog + short license tip |
| Both | Never mixed in one retrieval. Domain filter on every search |

---

## 4. Scope

### 4.1 In scope (MVP)

- One-page chat (ASP.NET Core + static UI)
- Domain router + session lock
- Local file KB + hybrid RAG (always on)
- Optional Azure AI Search hybrid (keyword + vector)
- Optional Foundry / Azure OpenAI grounded compose
- Admin reload / import / sync-search
- MCP tools on the same app
- IIS OutOfProcess package

### 4.2 Out of scope (MVP)

- Live Planview tenant OAuth health check (Phase 2 — designed below)
- Exact commercial prices in chat
- CRM write without human approval

### 4.3 Phase 2 (Agentic)

- Partner Audit Agent: OAuth 2.0 + PKCE → Planview ID → read-only APIs → bought vs used report
- Solution Builder / Delivery agents behind MCP
- Human approval gate before publish

---

## 5. Chat UX Rules (to-the-point)

1. One headline product or hypothesis.
2. One short why (≤ 2 sentences).
3. At most one secondary line (service, tip, or seat hint).
4. At most one open question when evidence is thin.
5. Sources collapsed by default.
6. One primary CTA (discovery / sales).
7. Never invent a price. Budget questions → handoff.

This matches the “live query” chatbot style: clear card, short bullets, sources, next step — without dumping a full SE brief into the chat.

---

## 6. Context Switch: Planview ↔ Salesforce

**One front door, two expert rooms, one sales exit.**

Priority:

1. UI chip  
2. Session domain lock  
3. Keyword / product router  
4. Clarify if still ambiguous  

Retrieval is **always** hard-filtered by domain. The model never searches both KBs in one turn.

Diagram: `diagrams/02-domain-routing-context-switch.drawio`

---

## 7. High-Level Architecture (Layered)

Aligned to the Central MCP + Foundry target architecture.

| Layer | What |
|-------|------|
| L1 Clients | Web chat, Teams / Copilot later, MCP callers |
| L1 Edge | WAF / rate limit / Entra or anonymous pilot |
| L1 Gateway | .NET 8 ASP.NET Core (`AGONEAdvisor`) |
| L2 Orchestration | Domain router, Planview discovery engine, Salesforce advisor, optional Foundry composer |
| L2 Governance | Admin API key, channel = customer \| internal, App Insights |
| L3 MCP | Same process `/mcp` — advise, rag_search, list_products, kb_stats, sync_ai_search |
| L4 Knowledge | Local `data/knowledge` + **one** Azure AI Search index `agone-advisor-kb` with `domain` |

Diagrams:

- `diagrams/01-high-level-architecture.drawio` — MVP end-to-end  
- `diagrams/07-layered-architecture-mcp.drawio` — layered MCP / Foundry target  
- `diagrams/08-partner-oauth-healthcheck.drawio` — Phase 2 tenant health check  

---

## 8. Knowledge & AI Search

### 8.1 One index for both domains

**Recommendation: one Azure AI Search index, not two.**

Both Planview and Salesforce chunks share `agone-advisor-kb`. Isolation is the filter `domain eq 'planview'|'salesforce'`. Use two indexes only if SKUs, vector size, or lifecycle must diverge later.

Full ops guide: [`../architecture/AI-SEARCH-KB.md`](../architecture/AI-SEARCH-KB.md)

### 8.2 Populate the index

1. Update `data/knowledge/planview|salesforce` and `documents/...`  
2. `POST /api/admin/kb/reload`  
3. Enable `AzureOpenAI` embeddings + `AzureAiSearch`  
4. `POST /api/admin/kb/sync-search` (or MCP `agone_sync_ai_search`)  
5. Smoke-test both domains  

Local hybrid RAG remains the IIS fallback when cloud keys are off.

### 8.3 Planview sources (live)

- AdaptiveWork vs Portfolios partner discovery guide  
- Aventra Planview Marketplace discovery content  
- Partner discovery & value-selling field guide  
- `discovery-rules.json` (signals, services, questions)  
- Product catalog records  

### 8.4 Salesforce sources

- Curated `salesforce/products.json` (Sales Cloud, Service, CPQ, etc.)  
- Optional document drops under `documents/salesforce/`  

---

## 9. Request Pipeline

```
Message → Route domain → Retrieve (AI Search | local) 
        → Planview: essential-need hypothesis + one service
        → Salesforce: top catalog product + short tip
        → Optional Foundry rewrite (primary must stay trusted)
        → Compact card + handoff
```

Diagram: `diagrams/05-sequence-advisory-flow.drawio`

---

## 10. Phase 2 — Partner Tenant Health Check (designed)

From the OAuth 2.0 + PKCE architecture:

1. Customer admin clicks **Connect Planview Tenant** in partner portal / agent UI.  
2. Planview ID (corporate SSO) grants **read-only** scopes; short-lived token.  
3. Audit agent (MCP) gathers in parallel: Admin REST usage, optional maturity MCP, partner CRM purchased SKUs.  
4. Output: unused modules, over-licensed users, upsell signals — **bought vs used**.  

Zero-trust boundary: customer authenticates; tokens expire; tenant isolation; no write scopes in the health check.

This is **not** in the MVP IIS package. It is the next agent behind the same MCP / Foundry shell.

---

## 11. Security & Channels

| Channel | Tools |
|---------|-------|
| `customer` | Advise + handoff only. No write tools. |
| `internal` | Same advice + registered read tools when `Agentic:Enabled` |

Admin mutations require `X-AGONE-Admin-Key`.  
Secrets in Key Vault / IIS env. Never put API keys in the static UI.

---

## 12. BOM (summary)

| Env | Compute | AI | Search | Notes |
|-----|---------|----|--------|-------|
| Dev | Local / IIS Express | Optional Foundry | Optional Search | File KB enough |
| QA | IIS or App Service | Shared Foundry | Shared index slot | Sync from QA KB |
| Prod | IIS or App Service | Prod Foundry | Prod `agone-advisor-kb` | Rate limit + monitoring |

Detail: [`02-BOM-DEV-QA-PROD.md`](./02-BOM-DEV-QA-PROD.md)

---

## 13. Roadmap

| Phase | Deliverable |
|-------|-------------|
| MVP (now) | Short chat, dual-domain KB, one AI Search index, MCP, IIS package, Aventra Planview discovery |
| Phase 2 | OAuth tenant health check, CRM draft with approval |
| Phase 3 | Publish / delivery agent, Teams channel, FinOps dashboards |

---

## 14. Success Criteria

- Planview and Salesforce answers never cross-contaminate.  
- Median answer is scannable in under 10 seconds.  
- KB updates without redeploy (`reload` + `sync-search`).  
- MCP clients get the same advise contract as the UI.  

---

## 15. References

- [`../architecture/FOUNDRY-HYBRID-RAG.md`](../architecture/FOUNDRY-HYBRID-RAG.md)  
- [`../architecture/AI-SEARCH-KB.md`](../architecture/AI-SEARCH-KB.md)  
- [`../deploy/IIS-DEPLOY.md`](../deploy/IIS-DEPLOY.md)  
- Draw.io pack in `diagrams/`  
